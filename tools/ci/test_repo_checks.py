"""Unit tests for repo_checks.py. Run from the repository root:  python -m unittest discover -s tools/ci"""

import unittest

import repo_checks

ROOT = "unity/P/Assets"


class MetaFileTests(unittest.TestCase):
    def test_assets_and_folders_with_meta_pass(self):
        tracked = [
            f"{ROOT}/A.meta",
            f"{ROOT}/A/x.cs",
            f"{ROOT}/A/x.cs.meta",
        ]
        self.assertEqual(repo_checks.check_meta_files(tracked, ROOT), [])

    def test_missing_meta_for_a_file_and_its_folder(self):
        tracked = [f"{ROOT}/A/x.cs"]
        self.assertEqual(
            repo_checks.check_meta_files(tracked, ROOT),
            [f"Missing .meta: {ROOT}/A", f"Missing .meta: {ROOT}/A/x.cs"],
        )

    def test_orphaned_meta(self):
        tracked = [f"{ROOT}/gone.cs.meta"]
        self.assertEqual(
            repo_checks.check_meta_files(tracked, ROOT),
            [f"Orphaned .meta (no asset or folder): {ROOT}/gone.cs.meta"],
        )

    def test_hidden_and_tilde_names_need_no_meta(self):
        tracked = [f"{ROOT}/.hidden/x.txt", f"{ROOT}/Docs~/readme.md"]
        self.assertEqual(repo_checks.check_meta_files(tracked, ROOT), [])

    def test_files_outside_assets_are_ignored(self):
        self.assertEqual(repo_checks.check_meta_files(["docs/ja/a.md", "unity/P/Packages/manifest.json"], ROOT), [])


class GuidTests(unittest.TestCase):
    def test_duplicate_guid(self):
        guid = "0123456789abcdef0123456789abcdef"
        metas = {"a.meta": f"fileFormatVersion: 2\nguid: {guid}\n", "b.meta": f"guid: {guid.upper()}\n"}
        self.assertEqual(repo_checks.check_duplicate_guids(metas), [f"Duplicate GUID {guid}: a.meta, b.meta"])

    def test_distinct_guids(self):
        metas = {"a.meta": "guid: " + "1" * 32, "b.meta": "guid: " + "2" * 32}
        self.assertEqual(repo_checks.check_duplicate_guids(metas), [])


class StringTableTests(unittest.TestCase):
    def test_same_keys_pass(self):
        tables = {"ja.json": '{"strings": {"a": "あ"}}', "en.json": '{"strings": {"a": "A"}}'}
        self.assertEqual(repo_checks.check_string_tables(tables), [])

    def test_missing_key_is_reported_for_the_file_without_it(self):
        tables = {"ja.json": '{"strings": {"a": "あ", "b": "い"}}', "en.json": '{"strings": {"a": "A"}}'}
        self.assertEqual(repo_checks.check_string_tables(tables), ["Missing key in en.json: b"])

    def test_invalid_json_and_missing_strings(self):
        tables = {"ja.json": "{", "en.json": '{"locale": "en"}'}
        errors = repo_checks.check_string_tables(tables)
        self.assertEqual(len(errors), 2)
        self.assertTrue(errors[0].startswith('No "strings" object in en.json'))
        self.assertTrue(errors[1].startswith("Invalid JSON in ja.json"))


class SbomTests(unittest.TestCase):
    LOCK = '{"dependencies": {"com.unity.ugui": {"version": "2.6.0"}, "com.unity.modules.ui": {"version": "1.0.0"}}}'
    WORKFLOW = "steps:\n  - uses: actions/checkout@v4\n  - uses: ./local-action\n"

    @staticmethod
    def component(reference, version="1", scope="required"):
        return {"bom-ref": reference, "name": reference, "version": version, "licenses": [{"license": {"id": "MIT"}}], "scope": scope}

    def sbom(self, *components):
        import json
        return json.dumps({"bomFormat": "CycloneDX", "components": list(components)})

    def required(self):
        tracked = ["unity/VirtualVesselStudio/Assets/ThirdParty/Font/Font.ttf", "unity/VirtualVesselStudio/Assets/ThirdParty/Font.meta"]
        return repo_checks.sbom_requirements(self.LOCK, tracked, {"ci.yml": self.WORKFLOW})

    def test_requirements_skip_modules_and_local_actions(self):
        self.assertEqual(self.required(), {"unity-package:com.unity.ugui": "2.6.0", "asset:Font": None, "github-action:actions/checkout@v4": None})

    def test_complete_sbom_passes(self):
        sbom = self.sbom(self.component("unity-package:com.unity.ugui", "2.6.0"), self.component("asset:Font"), self.component("github-action:actions/checkout@v4", scope="excluded"))
        self.assertEqual(repo_checks.check_sbom(sbom, self.required()), [])

    def test_the_application_has_the_project_version(self):
        sbom = '{"metadata": {"component": {"version": "0.4.1"}}}'
        self.assertEqual(repo_checks.check_sbom_application_version(sbom, "PlayerSettings:\n  bundleVersion: 0.4.1\n"), [])
        self.assertEqual(
            repo_checks.check_sbom_application_version(sbom, "PlayerSettings:\n  bundleVersion: 0.5.0\n"),
            ["SBOM: the application is 0.4.1, but the project version is 0.5.0"])
        self.assertEqual(len(repo_checks.check_sbom_application_version(sbom, "PlayerSettings:\n")), 1)

    def test_missing_wrong_version_and_stale_entries(self):
        sbom = self.sbom(self.component("unity-package:com.unity.ugui", "2.5.0"), self.component("asset:Old"))
        errors = repo_checks.check_sbom(sbom, self.required())
        self.assertIn("SBOM: unity-package:com.unity.ugui is 2.5.0, but the repository uses 2.6.0", errors)
        self.assertIn("SBOM: missing asset:Font", errors)
        self.assertIn("SBOM: missing github-action:actions/checkout@v4", errors)
        self.assertIn("SBOM: asset:Old is listed but no longer used", errors)

    UV_LOCK = """version = 1

[[package]]
name = "Hf_Xet"
version = "1.8.0"
source = { registry = "https://pypi.org/simple" }
wheels = [
    { url = "https://x/hf_xet.whl" },
]

[[package]]
name = "triton"
version = "3.3.1"
source = { registry = "https://pypi.org/simple" }

[[package]]
name = "voice-lab-rvc"
version = "0.0.1"
source = { virtual = "." }
dependencies = [
    { name = "triton", marker = "sys_platform == 'linux'" },
]
"""

    def test_uv_lock_lists_every_package_but_the_project(self):
        self.assertEqual(repo_checks.uv_lock_requirements(self.UV_LOCK), {"pypi:hf-xet": "1.8.0", "pypi:triton": "3.3.1"})

    def test_a_locked_package_missing_from_the_sbom_or_no_longer_locked(self):
        sbom = self.sbom(self.component("pypi:hf-xet", "1.8.0", "excluded"), self.component("pypi:old", "1", "excluded"))
        errors = repo_checks.check_sbom(sbom, repo_checks.uv_lock_requirements(self.UV_LOCK))
        self.assertEqual(errors, ["SBOM: missing pypi:triton", "SBOM: pypi:old is listed but no longer used"])

    def test_an_embedded_package_needs_the_pinned_version(self):
        lock = '{"dependencies": {"com.example.plugin": {"version": "file:com.example.plugin", "source": "embedded"}}}'
        pinned = repo_checks.pinned_packages(['{"package": "com.example.plugin", "version": "1.2.3", "url": "u"}', '{"other": 1}'])
        self.assertEqual(pinned, {"com.example.plugin": "1.2.3"})
        self.assertEqual(repo_checks.sbom_requirements(lock, [], {}, pinned), {"unity-package:com.example.plugin": "1.2.3"})

    def test_a_pinned_package_is_required_before_it_is_fetched(self):
        required = repo_checks.sbom_requirements('{"dependencies": {}}', [], {}, {"com.example.plugin": "1.2.3"})
        self.assertEqual(required, {"unity-package:com.example.plugin": "1.2.3"})

    GIT_LOCK = '{"dependencies": {"com.example.git": {"version": "https://example.com/r.git?path=/P#v0.131.4", "source": "git"}}}'

    def test_a_git_package_needs_the_version_of_its_tag(self):
        self.assertEqual(repo_checks.sbom_requirements(self.GIT_LOCK, [], {}), {"unity-package:com.example.git": "0.131.4"})
        self.assertEqual(repo_checks.check_git_packages(self.GIT_LOCK), [])

    def test_a_git_package_without_a_tag_is_an_error(self):
        lock = '{"dependencies": {"com.example.git": {"version": "https://example.com/r.git?path=/P", "source": "git"}}}'
        self.assertEqual(len(repo_checks.check_git_packages(lock)), 1)

    def test_git_tag_versions(self):
        self.assertEqual(repo_checks.git_tag_version("u#v1.2.3"), "1.2.3")
        self.assertEqual(repo_checks.git_tag_version("u#release-1"), "release-1")
        self.assertIsNone(repo_checks.git_tag_version("u"))

    MANIFEST = '{"package": "com.example.plugin", "version": "1.2.3", "url": "https://example.com/p.tgz", "sha256": "' + "a" * 64 + '"}'

    def test_a_well_formed_manifest_passes(self):
        self.assertEqual(repo_checks.check_deps_manifest("m.json", self.MANIFEST), [])

    def test_a_manifest_needs_https_and_hashes(self):
        bad = '{"package": "p", "version": "1", "url": "http://example.com/p.tgz", "sha256": "ABC", "models": [{"file": "m.bytes"}]}'
        errors = repo_checks.check_deps_manifest("m.json", bad)
        self.assertIn("m.json: url must be https", errors)
        self.assertIn("m.json: sha256 must be 64 lowercase hex digits", errors)
        self.assertIn("m.json: every model needs a file and a sha256", errors)

    def test_the_sbom_records_the_pinned_download(self):
        component = self.component("unity-package:com.example.plugin", "1.2.3")
        component["hashes"] = [{"alg": "SHA-256", "content": "a" * 64}]
        component["externalReferences"] = [{"type": "distribution", "url": "https://example.com/p.tgz"}]
        self.assertEqual(repo_checks.check_pinned_sbom(self.sbom(component), [self.MANIFEST]), [])

        component["hashes"] = [{"alg": "SHA-256", "content": "b" * 64}]
        component["externalReferences"] = []
        errors = repo_checks.check_pinned_sbom(self.sbom(component), [self.MANIFEST])
        self.assertIn("SBOM: unity-package:com.example.plugin SHA-256 differs from tools/deps", errors)
        self.assertIn("SBOM: unity-package:com.example.plugin distribution URL differs from tools/deps", errors)

    def test_nested_components_need_a_license_and_scope(self):
        parent = self.component("unity-package:com.unity.ugui", "2.6.0")
        parent["components"] = [{"bom-ref": "inner", "name": "inner", "version": "1"}]
        errors = repo_checks.check_sbom(self.sbom(parent), {})
        self.assertIn("SBOM: inner has no license", errors)
        self.assertIn("SBOM: inner needs a scope (required, optional, or excluded)", errors)


class ControlCharacterTests(unittest.TestCase):
    def test_a_vertical_tab_in_a_path_is_found_and_tabs_and_line_ends_are_not(self):
        texts = {"a.ps1": "x = 'services\x0boice-lab'\r\n\tok\n", "b.md": "fine\ttext\r\n"}
        self.assertEqual(repo_checks.check_control_characters(texts), ["a.ps1:1: control character U+000B"])


class DocPairTests(unittest.TestCase):
    def test_pairs_pass_and_assets_are_ignored(self):
        tracked = ["docs/ja/ui/a.md", "docs/en/ui/a.md", "docs/assets/ui/styleboard.html"]
        self.assertEqual(repo_checks.check_doc_pairs(tracked), [])

    def test_missing_translation(self):
        tracked = ["docs/ja/ui/a.md", "docs/ja/ui/b.md", "docs/en/ui/a.md"]
        self.assertEqual(repo_checks.check_doc_pairs(tracked), ["Missing docs/en/ui/b.md"])


if __name__ == "__main__":
    unittest.main()


class LicenseFileTests(unittest.TestCase):
    MAP = """{ "files": {
        "LICENSE": "LICENSE",
        "licenses/Font-OFL.txt": "unity/VirtualVesselStudio/Assets/ThirdParty/Font/OFL.txt",
        "licenses/Pkg-LICENSE.md": "unity/VirtualVesselStudio/Library/PackageCache/com.example@*/LICENSE.md"
    } }"""
    TRACKED = ["LICENSE", "unity/VirtualVesselStudio/Assets/ThirdParty/Font/OFL.txt", "unity/VirtualVesselStudio/Assets/ThirdParty/Font/OFL.txt.meta"]

    def test_a_complete_map_passes(self):
        sbom_files = {"app": ["LICENSE"], "asset:Font": ["licenses/Font-OFL.txt"], "pkg": ["licenses/Pkg-LICENSE.md"]}
        self.assertEqual(repo_checks.check_license_files(self.MAP, sbom_files, self.TRACKED), [])

    def test_the_sbom_names_a_file_that_is_not_shipped(self):
        errors = repo_checks.check_license_files(self.MAP, {"pkg": ["licenses/Other.md"]}, self.TRACKED)
        self.assertEqual(errors, ["SBOM: pkg names licenses/Other.md, which tools/release/license-files.json does not ship"])

    def test_a_third_party_license_must_be_shipped(self):
        tracked = self.TRACKED + ["unity/VirtualVesselStudio/Assets/ThirdParty/Icons/LICENSE.txt"]
        errors = repo_checks.check_license_files(self.MAP, {}, tracked)
        self.assertEqual(errors, ["tools/release/license-files.json: unity/VirtualVesselStudio/Assets/ThirdParty/Icons/LICENSE.txt is not shipped"])

    def test_sources_in_git_must_exist_and_paths_stay_inside(self):
        text = """{ "files": { "NOTICE": "NOTICE", "../x": "LICENSE", "licenses/a": "docs/*.md" } }"""
        errors = repo_checks.check_license_files(text, {}, ["LICENSE"])
        self.assertEqual(errors, [
            "tools/release/license-files.json: ../x must be a relative path inside the package",
            "tools/release/license-files.json: the source of NOTICE is not in Git: NOTICE",
            "tools/release/license-files.json: only sources outside Git may use '*' (licenses/a)",
        ])

    def test_sbom_license_files_include_the_application_and_nested_components(self):
        sbom = """{ "metadata": { "component": { "bom-ref": "app", "properties": [ { "name": "virtual-vessel-studio:license-file", "value": "LICENSE" } ] } },
            "components": [ { "bom-ref": "a", "components": [ { "bom-ref": "b", "properties": [
                { "name": "virtual-vessel-studio:license-file", "value": "licenses/b.txt" }, { "name": "other", "value": "x" } ] } ] } ] }"""
        self.assertEqual(repo_checks.sbom_license_files(sbom), {"app": ["LICENSE"], "b": ["licenses/b.txt"]})


class ModuleReferenceTests(unittest.TestCase):
    def test_references_are_gathered_by_module(self):
        asmdefs = {
            "a.asmdef": '﻿{ "name": "VirtualVessel.Avatar.Vrm", "references": ["VirtualVessel.Avatar", "VirtualVessel.Core", "UniVRM"] }',
            "b.asmdef": '{ "name": "VirtualVessel.Avatar", "references": ["VirtualVessel.Tracking"] }',
            "c.asmdef": '{ "name": "Other", "references": ["VirtualVessel.UI"] }',
        }
        self.assertEqual(repo_checks.module_references(asmdefs), ({"Avatar": {"Core", "Tracking"}}, []))

    def test_lower_layers_and_listed_pairs_pass(self):
        references = {"UI": {"Stage", "Core"}, "Stage": {"Video", "Capture"}, "Video": {"Diagnostics"}}
        self.assertEqual(repo_checks.check_module_references(references), [])

    def test_a_higher_layer_or_an_unlisted_pair_fails(self):
        references = {"Stage": {"UI", "Audio"}, "Capture": {"Tracking"}, "Gadget": set()}
        self.assertEqual(repo_checks.check_module_references(references), [
            "Module Capture must not reference Tracking (system design 2.5)",
            "Module Gadget has no layer in system design 2.5",
            "Module Stage must not reference Audio (system design 2.5)",
            "Module Stage must not reference UI (system design 2.5)",
        ])
