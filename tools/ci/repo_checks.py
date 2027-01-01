"""Repository checks that need no Unity: run on every pull request (development workflow 18.1).

Checks the files tracked by git:

* Unity .meta files: every asset and folder under Assets/ has one, every .meta has its asset,
  and no two .meta files share a GUID (a common result of copying or merging assets).
* String tables: every locale file parses and has the same keys as the others.
* Documentation: docs/ja and docs/en contain the same documents.
* Control characters: no source or text file holds one other than tab, line feed, and carriage return.
  A script that writes "\v" or "\b" into a path without a raw string leaves one, which reads as a path
  that does not exist (build-release.ps1 copied nothing of Voice Lab for that reason, 2026-11-14).
* SBOM: sbom/virtual-vessel-studio.cdx.json lists every Unity package with its locked version,
  every folder of Assets/ThirdParty, and every GitHub Action the workflows use, each with a
  license and a scope. An embedded package fetched by a script (tools/deps/*.json) is checked
  against the version pinned there, since the lock file only says "file:". A package from a Git
  URL must pin a tag (#v1.2.3), and the SBOM records that version. Every package of a Python
  component's uv.lock (services/*/uv.lock) is listed as pypi:<name> with its locked version, even
  one that a platform marker keeps off Windows, since the lock is what the build resolves from.
  The application itself has the project version (bundleVersion), which the credits screen shows from here.
* Fetched dependencies: each tools/deps manifest is well formed (an https URL, SHA-256 values),
  and the SBOM entry of its package records the same download URL and SHA-256.
* License files: tools/release/license-files.json maps each shipped license file to its source.
  Every file an SBOM component names (property virtual-vessel-studio:license-file) is in it, every
  license file of Assets/ThirdParty is shipped, and sources kept in Git exist.
* Module references: the runtime assemblies of Assets/VirtualVessel reference other modules only in
  the directions system design 2.5 allows: a higher layer references a lower one, and feature modules
  reference each other only through the listed pairs. Test and Editor assemblies are not checked.

Run from the repository root:  python tools/ci/repo_checks.py
Standard library only; Python 3.10 or later.
"""

from __future__ import annotations

import json
import posixpath
import re
import subprocess
import sys
from collections import defaultdict
from pathlib import Path
from typing import Iterable, Mapping

ASSETS_ROOT = "unity/VirtualVesselStudio/Assets"
STRING_TABLE_DIRS = ("unity/VirtualVesselStudio/Assets/VirtualVessel/UI/Strings",)
DOC_LANGUAGES = ("ja", "en")
SBOM_PATH = "sbom/virtual-vessel-studio.cdx.json"
PROJECT_SETTINGS = "unity/VirtualVesselStudio/ProjectSettings/ProjectSettings.asset"
PACKAGES_LOCK = "unity/VirtualVesselStudio/Packages/packages-lock.json"
THIRD_PARTY_ROOT = "unity/VirtualVesselStudio/Assets/ThirdParty"
WORKFLOWS_DIR = ".github/workflows"
DEPS_DIR = "tools/deps"
LICENSE_FILES_PATH = "tools/release/license-files.json"
LICENSE_FILE_PROPERTY = "virtual-vessel-studio:license-file"

MODULES_ROOT = "unity/VirtualVesselStudio/Assets/VirtualVessel"

# System design 2.5: each module's layer; a module may reference modules of lower layers.
MODULE_LAYERS = {
    "Core": 0,
    "Diagnostics": 1,
    "ProjectData": 2,
    "ExternalServices": 2,
    "Capture": 3,
    "Audio": 3,
    "Tracking": 3,
    "Avatar": 3,
    "Voice": 3,
    "Video": 3,
    "Stage": 3,
    "Streaming": 3,
    "VoiceLab": 3,
    "Updates": 3,
    "UI": 4,
    "Application": 5,
}

# System design 2.5: the only references allowed between modules of the same layer.
ALLOWED_SAME_LAYER = {
    ("Tracking", "Capture"),
    ("Avatar", "Tracking"),
    ("Voice", "Audio"),
    ("Stage", "Capture"),
    ("Stage", "Video"),
    ("Streaming", "Video"),
    ("VoiceLab", "Voice"),
}

# Sources that are not in Git: fetched by tools/deps or resolved by Unity, so only the build sees them.
UNTRACKED_SOURCE_ROOTS = (
    "unity/VirtualVesselStudio/Library/",
    "unity/VirtualVesselStudio/Packages/com.github.homuler.mediapipe/",
)

_THIRD_PARTY_LICENSE = re.compile(r"^(OFL|LICENSE|COPYING|NOTICE)", re.IGNORECASE)

_USES = re.compile(r"^\s*(?:-\s*)?uses:\s*([^\s#]+)", re.MULTILINE)

_UV_LOCK = re.compile(r"^services/[^/]+/uv\.lock$")
_LOCK_PACKAGE = re.compile(r"^\[\[package\]\]\n(.*?)(?=(?:^\[)|\Z)", re.MULTILINE | re.DOTALL)
_LOCK_FIELD = re.compile(r'^(name|version|source) = (.*)$', re.MULTILINE)

# Text files the control-character check reads; Unity's serialized assets are left to Unity.
TEXT_EXTENSIONS = (".cs", ".ps1", ".psm1", ".py", ".md", ".json", ".toml", ".lock", ".yml", ".yaml", ".uss", ".uxml",
                   ".asmdef", ".cpp", ".h", ".hpp", ".c", ".txt", ".html", ".css", ".js", ".cmake", ".bat", ".cmd")
_CONTROL = re.compile(r"[\x00-\x08\x0b\x0c\x0e-\x1f\x7f]")

_GUID = re.compile(r"^guid:\s*([0-9a-fA-F]{32})\s*$", re.MULTILINE)


def is_ignored_by_unity(path: str) -> bool:
    """Unity skips hidden names and names ending with '~'; they need no .meta file."""
    return any(part.startswith(".") or part.endswith("~") for part in path.split("/"))


def check_meta_files(tracked: Iterable[str], root: str = ASSETS_ROOT) -> list[str]:
    """Missing and orphaned .meta files under root, given the tracked paths (POSIX, repository-relative)."""
    prefix = root.rstrip("/") + "/"
    paths = {p for p in tracked if p.startswith(prefix) and not is_ignored_by_unity(p[len(prefix):])}
    metas = {p for p in paths if p.endswith(".meta")}
    assets = paths - metas

    folders: set[str] = set()
    for asset in assets:
        parent = posixpath.dirname(asset)
        while parent.startswith(prefix):
            folders.add(parent)
            parent = posixpath.dirname(parent)

    errors = []
    for item in sorted(assets | folders):
        if item + ".meta" not in metas:
            errors.append(f"Missing .meta: {item}")

    for meta in sorted(metas):
        target = meta[: -len(".meta")]
        if target not in assets and target not in folders:
            errors.append(f"Orphaned .meta (no asset or folder): {meta}")

    return errors


def check_duplicate_guids(meta_contents: Mapping[str, str]) -> list[str]:
    """.meta files that share a GUID, given each .meta path and its text."""
    owners: dict[str, list[str]] = defaultdict(list)
    for path, text in meta_contents.items():
        match = _GUID.search(text)
        if match:
            owners[match.group(1).lower()].append(path)

    return [
        f"Duplicate GUID {guid}: {', '.join(sorted(paths))}"
        for guid, paths in sorted(owners.items())
        if len(paths) > 1
    ]


def check_string_tables(tables: Mapping[str, str]) -> list[str]:
    """Parse errors and key differences between the locale files of one string table folder."""
    errors = []
    keys: dict[str, set[str]] = {}
    for path, text in sorted(tables.items()):
        try:
            data = json.loads(text)
        except json.JSONDecodeError as error:
            errors.append(f"Invalid JSON in {path}: {error}")
            continue

        strings = data.get("strings") if isinstance(data, dict) else None
        if not isinstance(strings, dict):
            errors.append(f"No \"strings\" object in {path}")
            continue

        keys[path] = set(strings)

    everything = set().union(*keys.values()) if keys else set()
    for path, own in sorted(keys.items()):
        for key in sorted(everything - own):
            errors.append(f"Missing key in {path}: {key}")

    return errors


def check_control_characters(texts: Mapping[str, str]) -> list[str]:
    """Control characters other than tab, line feed, and carriage return, by file and line. Pure."""
    errors = []
    for path, text in sorted(texts.items()):
        for number, line in enumerate(text.split("\n"), 1):
            for match in _CONTROL.finditer(line):
                errors.append(f"{path}:{number}: control character U+{ord(match.group()):04X}")
    return errors


def check_doc_pairs(tracked: Iterable[str], languages: tuple[str, ...] = DOC_LANGUAGES) -> list[str]:
    """Documents that exist under one docs/<language> folder but not the others."""
    by_language = {
        language: {p[len(f"docs/{language}/"):] for p in tracked if p.startswith(f"docs/{language}/")}
        for language in languages
    }
    everything = set().union(*by_language.values())
    return [
        f"Missing docs/{language}/{document}"
        for language in languages
        for document in sorted(everything - by_language[language])
    ]


def pinned_packages(manifests: Iterable[str]) -> dict[str, str]:
    """Package name to version from the tools/deps manifests that fetch embedded packages."""
    pinned = {}
    for text in manifests:
        data = json.loads(text)
        if "package" in data and "version" in data:
            pinned[data["package"]] = data["version"]
    return pinned


_SHA256 = re.compile(r"^[0-9a-f]{64}$")


def check_deps_manifest(path: str, text: str) -> list[str]:
    """Problems in a tools/deps manifest: the fields the fetch script relies on."""
    try:
        data = json.loads(text)
    except json.JSONDecodeError as error:
        return [f"Invalid JSON in {path}: {error}"]

    errors = []
    for field in ("package", "version", "url", "sha256"):
        if not isinstance(data.get(field), str) or not data[field]:
            errors.append(f"{path}: needs {field}")

    if isinstance(data.get("url"), str) and not data["url"].startswith("https://"):
        errors.append(f"{path}: url must be https")
    if isinstance(data.get("sha256"), str) and not _SHA256.match(data["sha256"]):
        errors.append(f"{path}: sha256 must be 64 lowercase hex digits")

    for model in data.get("models", []):
        if not isinstance(model.get("file"), str) or not _SHA256.match(str(model.get("sha256", ""))):
            errors.append(f"{path}: every model needs a file and a sha256")

    return errors


def check_pinned_sbom(sbom: str, manifests: Iterable[str]) -> list[str]:
    """The SBOM entry of each fetched package records the manifest's download URL and SHA-256."""
    try:
        components = {c.get("bom-ref"): c for c in json.loads(sbom).get("components", [])}
    except json.JSONDecodeError:
        return []  # Reported by check_sbom.

    errors = []
    for text in manifests:
        data = json.loads(text)
        reference = f"unity-package:{data.get('package')}"
        component = components.get(reference)
        if component is None:
            continue  # Reported by check_sbom as missing.

        hashes = {h.get("alg"): h.get("content") for h in component.get("hashes", [])}
        if hashes.get("SHA-256") != data.get("sha256"):
            errors.append(f"SBOM: {reference} SHA-256 differs from tools/deps")
        urls = {r.get("url") for r in component.get("externalReferences", []) if r.get("type") == "distribution"}
        if data.get("url") not in urls:
            errors.append(f"SBOM: {reference} distribution URL differs from tools/deps")

    return errors


def sbom_requirements(packages_lock: str, tracked: Iterable[str], workflows: Mapping[str, str], pinned: Mapping[str, str] | None = None) -> dict[str, str | None]:
    """The SBOM entries the repository needs: bom-ref to required version (None when any version will do)."""
    pinned = pinned or {}
    required: dict[str, str | None] = {}
    for name, package in json.loads(packages_lock).get("dependencies", {}).items():
        # Built-in modules are part of the engine, listed once as the Unity Engine.
        if name.startswith("com.unity.modules."):
            continue
        if package.get("source") == "embedded":
            # The lock file only says "file:<folder>"; the version is the one the fetch script pins.
            required[f"unity-package:{name}"] = pinned.get(name)
        elif package.get("source") == "git":
            # The lock file has the Git URL; the version is the tag it pins.
            required[f"unity-package:{name}"] = git_tag_version(package.get("version", ""))
        else:
            required[f"unity-package:{name}"] = package.get("version")

    # A pinned package counts even in a working copy that has not fetched it, so the SBOM
    # check does not depend on whether the developer ran the script.
    for name, version in pinned.items():
        required[f"unity-package:{name}"] = version

    prefix = THIRD_PARTY_ROOT + "/"
    for path in tracked:
        if path.startswith(prefix):
            folder = path[len(prefix):].split("/")[0]
            if not folder.endswith(".meta") and "/" in path[len(prefix):]:
                required[f"asset:{folder}"] = None

    for text in workflows.values():
        for action in _USES.findall(text):
            if not action.startswith("./"):
                required[f"github-action:{action}"] = None

    return required


def uv_lock_requirements(lock: str) -> dict[str, str | None]:
    """The SBOM entries a uv.lock needs: pypi:<name> to its locked version.

    The project itself (a virtual or editable source) is ours, not a dependency. Read without
    tomllib, which is not in Python 3.10: uv writes each field of a package on its own line.
    """
    required: dict[str, str | None] = {}
    for block in _LOCK_PACKAGE.findall(lock):
        fields = {key: value for key, value in _LOCK_FIELD.findall(block)}
        source = fields.get("source", "")
        if "name" not in fields or "virtual" in source or "editable" in source:
            continue
        name = re.sub(r"[-_.]+", "-", fields["name"].strip('"').lower())
        version = fields.get("version")
        required[f"pypi:{name}"] = version.strip('"') if version else None
    return required


def git_tag_version(url: str) -> str | None:
    """The version a Git package URL pins with its tag (#v0.131.4 is 0.131.4), or None without one."""
    _, _, tag = url.partition("#")
    if not tag:
        return None
    return tag[1:] if re.fullmatch(r"v\d.*", tag) else tag


def check_git_packages(packages_lock: str) -> list[str]:
    """Unity packages from Git URLs that pin no tag, so a later resolve could fetch other code."""
    errors = []
    for name, package in json.loads(packages_lock).get("dependencies", {}).items():
        if package.get("source") == "git" and not git_tag_version(package.get("version", "")):
            errors.append(f"{PACKAGES_LOCK}: {name} comes from Git without a pinned tag (#vX.Y.Z)")
    return errors


def check_sbom(sbom: str, required: Mapping[str, str | None]) -> list[str]:
    """Problems in the CycloneDX SBOM: format, entries without a license or scope, and missing or stale entries."""
    try:
        document = json.loads(sbom)
    except json.JSONDecodeError as error:
        return [f"SBOM is not valid JSON: {error}"]

    if document.get("bomFormat") != "CycloneDX":
        return ["SBOM: bomFormat must be CycloneDX"]

    errors = []
    components: dict[str, dict] = {}
    pending = list(document.get("components", []))
    while pending:
        component = pending.pop()
        pending.extend(component.get("components", []))
        reference = component.get("bom-ref")
        if not reference:
            errors.append(f"SBOM component without bom-ref: {component.get('name')}")
            continue
        if reference in components:
            errors.append(f"SBOM: duplicate bom-ref {reference}")
        components[reference] = component
        if not component.get("version"):
            errors.append(f"SBOM: {reference} has no version")
        if not component.get("licenses"):
            errors.append(f"SBOM: {reference} has no license")
        if component.get("scope") not in ("required", "optional", "excluded"):
            errors.append(f"SBOM: {reference} needs a scope (required, optional, or excluded)")

    for reference, version in sorted(required.items()):
        component = components.get(reference)
        if component is None:
            errors.append(f"SBOM: missing {reference}")
        elif version is not None and component.get("version") != version:
            errors.append(f"SBOM: {reference} is {component.get('version')}, but the repository uses {version}")

    kinds = ("unity-package:", "asset:", "github-action:", "pypi:")
    for reference in sorted(components):
        if reference.startswith(kinds) and reference not in required:
            errors.append(f"SBOM: {reference} is listed but no longer used")

    return errors


def check_sbom_application_version(sbom: str, project_settings: str) -> list[str]:
    """The application's version in the SBOM, which the credits screen shows, is the project version."""
    try:
        version = json.loads(sbom).get("metadata", {}).get("component", {}).get("version")
    except json.JSONDecodeError:
        return []  # Reported by check_sbom.

    match = re.search(r"^\s*bundleVersion:\s*(\S+)\s*$", project_settings, re.MULTILINE)
    if match is None:
        return [f"{PROJECT_SETTINGS}: no bundleVersion"]
    if version != match.group(1):
        return [f"SBOM: the application is {version}, but the project version is {match.group(1)}"]
    return []


def sbom_license_files(sbom: str) -> dict[str, list[str]]:
    """The license files each SBOM component names, by bom-ref, including the application itself."""
    try:
        document = json.loads(sbom)
    except json.JSONDecodeError:
        return {}  # Reported by check_sbom.

    files: dict[str, list[str]] = {}
    pending = [document.get("metadata", {}).get("component", {})] + list(document.get("components", []))
    while pending:
        component = pending.pop()
        pending.extend(component.get("components", []))
        names = [p.get("value") for p in component.get("properties", []) if p.get("name") == LICENSE_FILE_PROPERTY]
        if names:
            files[component.get("bom-ref", component.get("name", "?"))] = names
    return files


def is_safe_relative_path(path: str) -> bool:
    """A path inside its root: relative, with forward slashes and no '..', '.', or empty parts."""
    if not path or path.startswith("/") or "\\" in path or ":" in path:
        return False
    return all(part not in ("", ".", "..") for part in path.split("/"))


def check_license_files(text: str, sbom_files: Mapping[str, list[str]], tracked: Iterable[str]) -> list[str]:
    """Problems in tools/release/license-files.json and in the SBOM's references to it."""
    try:
        files = json.loads(text).get("files")
    except (json.JSONDecodeError, AttributeError) as error:
        return [f"{LICENSE_FILES_PATH} is not a valid JSON object: {error}"]
    if not isinstance(files, dict) or not all(isinstance(k, str) and isinstance(v, str) for k, v in files.items()):
        return [f"{LICENSE_FILES_PATH}: 'files' must map package paths to source paths"]

    tracked_set = set(tracked)
    errors = []
    for target, source in sorted(files.items()):
        if not is_safe_relative_path(target):
            errors.append(f"{LICENSE_FILES_PATH}: {target} must be a relative path inside the package")
        if not is_safe_relative_path(source):
            errors.append(f"{LICENSE_FILES_PATH}: the source of {target} must be a relative path inside the repository")
        elif not source.startswith(UNTRACKED_SOURCE_ROOTS):
            if "*" in source:
                errors.append(f"{LICENSE_FILES_PATH}: only sources outside Git may use '*' ({target})")
            elif source not in tracked_set:
                errors.append(f"{LICENSE_FILES_PATH}: the source of {target} is not in Git: {source}")

    for reference, names in sorted(sbom_files.items()):
        for name in names:
            if name not in files:
                errors.append(f"SBOM: {reference} names {name}, which {LICENSE_FILES_PATH} does not ship")

    sources = set(files.values())
    for path in sorted(tracked_set):
        if posixpath.dirname(posixpath.dirname(path)) == THIRD_PARTY_ROOT and not path.endswith(".meta"):
            if _THIRD_PARTY_LICENSE.match(posixpath.basename(path)) and path not in sources:
                errors.append(f"{LICENSE_FILES_PATH}: {path} is not shipped")
    return errors


def module_of(assembly: str) -> str | None:
    """The module an assembly belongs to: VirtualVessel.Avatar.Vrm is Avatar. None for other assemblies. Pure."""
    parts = assembly.split(".")
    return parts[1] if len(parts) >= 2 and parts[0] == "VirtualVessel" else None


def module_references(asmdefs: Mapping[str, str]) -> tuple[dict[str, set[str]], list[str]]:
    """The modules each module's assemblies reference, from each .asmdef path and its text. Pure."""
    references: dict[str, set[str]] = defaultdict(set)
    errors = []
    for path, text in sorted(asmdefs.items()):
        try:
            data = json.loads(text.lstrip("﻿"))
        except json.JSONDecodeError as error:
            errors.append(f"Invalid JSON in {path}: {error}")
            continue

        module = module_of(data.get("name", ""))
        if module is None:
            continue
        own = references[module]
        for reference in data.get("references", []):
            target = module_of(reference)
            if target is not None and target != module:
                own.add(target)
    return dict(references), errors


def check_module_references(references: Mapping[str, Iterable[str]],
                            layers: Mapping[str, int] = MODULE_LAYERS,
                            same_layer: set[tuple[str, str]] = ALLOWED_SAME_LAYER) -> list[str]:
    """References between modules that system design 2.5 does not allow. Pure."""
    errors = []
    for module, targets in sorted(references.items()):
        if module not in layers:
            errors.append(f"Module {module} has no layer in system design 2.5")
            continue
        for target in sorted(targets):
            if target not in layers:
                errors.append(f"Module {target} has no layer in system design 2.5")
            elif layers[target] > layers[module] or (layers[target] == layers[module] and (module, target) not in same_layer):
                errors.append(f"Module {module} must not reference {target} (system design 2.5)")
    return errors


def tracked_files(repository: Path) -> list[str]:
    output = subprocess.run(
        ["git", "ls-files", "-z"], cwd=repository, check=True, capture_output=True
    ).stdout
    return [p for p in output.decode("utf-8").split("\0") if p]


def run(repository: Path) -> list[str]:
    tracked = tracked_files(repository)
    errors = check_meta_files(tracked)

    metas = {p: (repository / p).read_text(encoding="utf-8", errors="replace") for p in tracked if p.endswith(".meta")}
    errors += check_duplicate_guids(metas)

    for folder in STRING_TABLE_DIRS:
        tables = {
            p: (repository / p).read_text(encoding="utf-8")
            for p in tracked
            if posixpath.dirname(p) == folder and p.endswith(".json")
        }
        if not tables:
            errors.append(f"No string tables found in {folder}")
        errors += check_string_tables(tables)

    errors += check_doc_pairs(tracked)
    texts = {
        p: (repository / p).read_text(encoding="utf-8", errors="replace")
        for p in tracked
        if p.endswith(TEXT_EXTENSIONS) and (repository / p).is_file()
    }
    errors += check_control_characters(texts)

    asmdefs = {
        p: (repository / p).read_text(encoding="utf-8")
        for p in tracked
        if p.startswith(MODULES_ROOT + "/") and p.endswith(".asmdef") and "/Tests/" not in p and "/Editor/" not in p
    }
    references, asmdef_errors = module_references(asmdefs)
    errors += asmdef_errors
    errors += check_module_references(references)

    workflows = {
        p: (repository / p).read_text(encoding="utf-8")
        for p in tracked
        if posixpath.dirname(p) == WORKFLOWS_DIR and p.endswith((".yml", ".yaml"))
    }
    manifest_files = {
        p: (repository / p).read_text(encoding="utf-8")
        for p in tracked
        if posixpath.dirname(p) == DEPS_DIR and p.endswith(".json")
    }
    manifest_errors = [e for p, text in sorted(manifest_files.items()) for e in check_deps_manifest(p, text)]
    errors += manifest_errors
    manifests = [] if manifest_errors else list(manifest_files.values())
    packages_lock = (repository / PACKAGES_LOCK).read_text(encoding="utf-8")
    errors += check_git_packages(packages_lock)
    required = sbom_requirements(packages_lock, tracked, workflows, pinned_packages(manifests))
    for path in tracked:
        if _UV_LOCK.match(path):
            required.update(uv_lock_requirements((repository / path).read_text(encoding="utf-8")))
    if SBOM_PATH in tracked:
        sbom = (repository / SBOM_PATH).read_text(encoding="utf-8")
        errors += check_sbom(sbom, required)
        errors += check_pinned_sbom(sbom, manifests)
        errors += check_sbom_application_version(sbom, (repository / PROJECT_SETTINGS).read_text(encoding="utf-8"))
        if LICENSE_FILES_PATH in tracked:
            license_files = (repository / LICENSE_FILES_PATH).read_text(encoding="utf-8")
            errors += check_license_files(license_files, sbom_license_files(sbom), tracked)
        else:
            errors.append(f"Missing {LICENSE_FILES_PATH}")
    else:
        errors.append(f"Missing {SBOM_PATH}")

    return errors


def main() -> int:
    repository = Path(__file__).resolve().parents[2]
    errors = run(repository)
    for error in errors:
        print(error)

    if errors:
        print(f"\n{len(errors)} problem(s) found.")
        return 1

    print("Repository checks passed.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
