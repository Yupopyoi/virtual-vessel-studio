# Importing VRChat Avatars: Decisions and History

How it was decided to load VRChat avatars (unitypackage) entirely inside the application (system design 7.3), and to separate appearance settings from loading (system design 7.15). The detailed design is `docs/en/detailed-design/avatar-vrchat-import.md`.

## 2026-11-24: Survey of how assets are distributed

**Trigger:** Before deciding the 3D stage format (glTF, FBX, or Unity packages), we surveyed what BOOTH distributes and in which form.

**Findings (item counts on BOOTH tag and category pages, 2026-11-24):**

| Page | Count |
|---|---|
| Tag "VRChat" | 212,278 |
| Tag "3Dモデル" (3D model) | 77,623 |
| Category "3Dキャラクター" (3D character) | 22,067 |
| Tag "VRM" | 14,190 |
| Category "3D環境・ワールド" (3D environment, world) | 12,556 |
| Search "配信背景" (stream background) | 65,399 (mostly images and moving backgrounds) |

- Best-selling avatars are almost all made for VRChat and distributed as unitypackage plus FBX. The look (settings of shaders such as lilToon) and secondary motion (PhysBone) live in the unitypackage, and FBX alone lacks them.
- Some works include a VRM, sometimes with conditions (buyer only, and so on).
- The free tool that turns VRChat avatars into VRM (SoulFlame VRM Exporter, MPL-2.0) assumes Unity 2022.3.22f1 and the VRChat SDK. VSeeFace and Warudo also do not read FBX directly; they ask users to export to their own formats from Unity.
- As of 2026-11, the VRChat creator environment is Unity 2022.3.22f1. This version predates the fix for the vulnerability published in 2025-10 (CVE-2025-59489).

## 2026-11-24: Complete it inside the application

**Decision (user, 2026-11-24):** Instead of guiding users through VRM conversion tools, make the avatars usable entirely inside the application.

**Reason:** Installing an old Unity and gathering VRChat tools is a high barrier for people who have never used Unity. The user wants the workflow to be complete inside the application.

## 2026-11-24 to 25: Five avatars confirmed readable

Five freely distributed avatars were opened outside the repository (in a temporary folder). The avatar files were not added to the repository, because the works' terms forbid redistribution.

| | うーたん (U-tan) | Seed | Saji | ぷち尚也・ぷち柚希 (petit Naoya, petit Yuzuki) |
|---|---|---|---|---|
| Unity that made it (FBX importer version) | 2022.2 or later | 2019.3 | 2022.2 or later | 2022.2 or later |
| Shader | lilToon | VRChat standard (Toon Lit, Standard Lite) | Poiyomi Pro | lilToon (also Standard, MToon, Toon Lit fallbacks) |
| Secondary motion (PhysBone) | 7 | none | 15 | 3 |
| Other components | — | — | VRChat constraints | Nested prefabs of FaceEmo (an expression tool) |
| Mouth shapes / blink | 15 / yes | 15 / yes | 15 / yes | 15 / yes |

- A unitypackage is tar.gz, containing "GUID folder / `asset`, `asset.meta`, `pathname`". Apart from FBX and images, the contents are readable as Unity's text format (YAML).
- The human bone mapping comes from `humanDescription` in the FBX `.meta`, mouth shapes and blinks from the VRChat avatar descriptor, expressions from `.anim` files, and secondary motion from PhysBone values in the prefab.
- In U-tan, the Humanoid "Jaw" was assigned a front-hair bone. This is a common author mistake, so the jaw bone is not used.

### The IDs settings use to point at bones (fileID)

Prefab components (PhysBone and so on) point at bones in the FBX by IDs that Unity generates (fileIDs). How these IDs are computed is not published.

- The FBX files were loaded in Unity 6000.6.4f1 and every ID was dumped with `AssetDatabase.TryGetGUIDAndLocalFileIdentifier`. They matched the IDs referenced by prefabs made in Unity 2022 (the same across Unity versions).
- Using an external analysis (Awaken, "Computing Unity's fileIDs") as a lead, the following rule was confirmed. Read `XXH64(UTF-8(key), seed 0)` as a signed 64-bit integer.
  - GameObject: `Type:GameObject->//RootNode/root/<names below the prefab root joined with />0` (the root itself is `//RootNode/root`)
  - Component: the GameObject's identifier plus `/<type name>` (for example `Type:Transform->//RootNode/root/アーマチュア/Hips/Transform0`)
  - Mesh: `Type:Mesh-><mesh name>0`
  - The trailing number grows only when IDs collide (per the external analysis; it did not happen in the five avatars)
- Result: in five FBX files, every GameObject, Transform, SkinnedMeshRenderer, Mesh, and Animator matched (about 400 bones in total). Every bone referenced by prefab components resolved. The only unresolved IDs were the fixed ID that points at the prefab itself (`100100000`) and stale overrides for objects removed when the author rebuilt the FBX (22 in Saji; Unity ignores them too).
- Not yet confirmed: an FBX with a single top-level node (all five had several; per the external analysis the root is handled differently), and models with repeated bone names.

## 2026-11-25: Separate appearance from loading

**Trigger:** Shaders differ per author (three kinds in five avatars), and Poiyomi cannot be drawn identically in this system's URP (it is made for the Built-in Render Pipeline, and the paid version ships as locked shaders).

**Decision (user, 2026-11-25):** Import from the unitypackage and allow only the shaders to be set again later (system design 7.15).

**Compared:** Settling the appearance during import was rejected, because users could not fix it when it does not match, and import would become complex.

## 2026-11-25: Policy, dependencies, and order

**Decision (user, 2026-11-25):**

- Proceed with the architecture overview (import from unitypackage, appearance settings, layer division).
- Added dependencies: ufbx for FBX loading, and lilToon bundled as a shader (CLAUDE.md 31, 35).
- Build this before the 3D stage.

**Why it is not stored converted to VRM:** some authors forbid conversion to VRM. The original unitypackage is stored and assembled at each load.

**Popular paid avatars such as 真冬 (Mafuyu, ぷらすわん):** lilToon and PhysBone, the same structure as the five confirmed avatars (per its BOOTH page; the contents were not inspected). The body is likely readable. Separately sold outfits are mostly dressed with Modular Avatar and are not read in the first version (handled later as outfit changing).

## 2026-11-25: License check

Checked against the original texts at the distribution sources.

| Component | Version | License | Notes |
|---|---|---|---|
| ufbx | v0.23.1 | Choice of MIT or Unlicense; MIT is chosen and its notice kept | Decompression (DEFLATE) is its own implementation; no third-party code is included |
| lilToon | 2.4.1 | MIT | Unity 2022.3 or later, URP supported, includes fixes for Unity 6 |
| Bundled in lilToon: Unlit_WF_ShaderSuite | — | MIT (bundled notice); the current upstream is Zlib | Either may be distributed |
| Bundled in lilToon: GTAvaCrypt | — | MIT | |
| Bundled in lilToon: part of PoiyomiToonShader (UDIM Discard) | — | MIT | |
| Bundled in lilToon: VRC Light Volumes | — | MIT | `license.txt` included |
| Bundled in lilToon: OpenLit | 1.0.2 | CC0 | |
| Bundled in lilToon: Shadertoy "Simplest Fastest 2D Hash" (MdcfDj) | — | Unlicense | Random numbers for glitter. The page could not be read from here (403); the user confirmed `// LICENSE: http://unlicense.org/` at the top in a browser |

- What lilToon only references by name (LTCGI, AudioLink) contains no code. LTCGI is read only when its external package is present.
- Written in-house: XXH64 from the published algorithm specification (xxHash code is not copied), and the readers for unitypackage and Unity's text format.
- Poiyomi is not bundled. Only the user's material values are read.
- ufbx and lilToon are recorded in the SBOM (`sbom/virtual-vessel-studio.cdx.json`) in the change that adds them.

## 2026-11-29: Mapping secondary motion (provisional)

The formulas that map PhysBones to SpringBone values were decided provisionally (detailed design 6.6). They are the first formulas, before comparing with videos of the motion in VRChat.

- Reasoning: a PhysBone's `pull` is the strength of returning to the rest direction, which is SpringBone's `stiffnessForce`. `spring` is how readily momentum remains, the opposite of SpringBone's `dragForce` (damping). `immobile` is how little the bones follow the body's movement; SpringBone has nothing alike, so stronger damping approximates it.
- Coefficients: chosen so the five avatars' values (`pull` 0.04 to 0.53, `spring` 0 to 0.96) fall within the ranges VRM models commonly use (`stiffnessForce` about 0.5 to 2, `dragForce` 0.4 to 0.8). `gravity` 1 means hanging straight down, so it is made proportional to `stiffnessForce` to outweigh the returning force.
- Not used: value curves (change along the bones), `gravityFalloff`, `immobileType`, plane colliders, grabbing, and stretching.
- Next: watch the motion in the application, correct the coefficients if needed, and add to this record.

## 2026-11-29: lilToon installed by UPM

lilToon 2.4.1 was installed by UPM from a Git tag, as UniVRM is, rather than copied into `Assets/ThirdParty/lilToon` (`Packages/manifest.json`; `packages-lock.json` pins commit `e698a2f`).

- Reason: at Editor startup lilToon looks at the render pipeline (URP and so on) and rewrites the `.shader` files and `CurrentRP.txt` in its own folder. In `Assets`, files differing from upstream would enter the repository, and "unmodified" could not hold. With UPM, the rewriting happens only inside `Library/PackageCache` and never enters the repository. Installing by UPM is the way lilToon's README describes.
- Its feature settings are in `ProjectSettings/lilToonSetting.json`, which is committed. They start as the defaults (everything on). Turning off unused features to make the build smaller waits until how looks are mapped is settled.
- Checked: it loads without errors on Unity 6.6 with URP and switched itself to URP (`[lilToon] Switch BRP to URP`).
- The SBOM and the license files shipped with releases (lilToon's LICENSE and Third Party Notices, and VRC Light Volumes' license.txt) were added.
