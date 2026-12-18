# Virtual Vessel Studio

Rules Claude Code must follow in this repository. Section numbers are referenced from other documents and code (for example "CLAUDE.md 25"); do not renumber them. Background and rationale for humans are in the development workflow (`docs/<lang>/development/development-workflow.md`).

Virtual Vessel Studio is a Windows-first integrated application for VTuber streaming, setup, and content creation, with Unity as the main runtime. Domains: 3D avatars, tracking, real-time voice conversion, audio, video capture, stages and rendering, streaming and recording, Voice Lab, Python-based training/generation/analysis, and native Windows plugins. It is one product, not a collection of experiments: preserve the architecture, module boundaries, runtime requirements, and user experience the documentation defines.

---

# 1. Source of Truth

Read the relevant documentation before a substantial change:

- Architecture: `docs/<lang>/architecture/system-design.md` (table of contents) and its chapters in `system-design/`. Do not renumber chapters or sections.
- Development workflow: `docs/<lang>/development/development-workflow.md`.
- Detailed designs: `docs/<lang>/detailed-design/`. Decisions: `docs/<lang>/decisions/`. UI: `docs/<lang>/ui/`.

Priority: (1) explicit user instructions for the task, (2) architecture documentation, (3) approved detailed design, (4) this file, (5) existing implementation and tests, (6) historical benchmarks and prototypes.

When implementation and documentation disagree, do not silently pick one. Decide whether it is an implementation bug, outdated documentation, an intentional temporary deviation, or a design change needing user approval. Never rewrite architecture documentation to justify an implementation.

# 2. Project Environment

Windows; Unity 6.6 (exact patch in `unity/VirtualVesselStudio/ProjectSettings/ProjectVersion.txt`); C#; C/C++ for native code; native Python + venv for development. Docker is not a development, runtime, or distribution dependency; do not make it mandatory without approval. Upgrade Unity only as an explicit maintenance task, never within unrelated work.

# 3. Architecture Invariants

Do not change these without explicit user approval.

## 3.1 Single-application user experience

Normal users see one application. Unity code, native plugins, local services, external processes, Python runtimes, and external OSS may be inside, but normal workflows must not expose Python commands, venvs, pip, process IDs, internal ports, or external OSS directory structures. Developer diagnostics may.

## 3.2 Unity-centered runtime

Unity is the center of the streaming runtime: lifecycle, avatars, tracking, real-time voice conversion, audio, capture, stages, cameras, video output, streaming, recording, runtime UI, diagnostics. Normal streaming must not require Python services.

## 3.3 Runtime and Setup separation

Python serves setup, generation, training, and analysis (voice generation and cloning, RVC training, voice analysis, datasets, model conversion, external component setup), started only when needed. Do not move streaming functionality into Python because it is easier there.

## 3.4 Real-time voice conversion

Real-time RVC inference runs in the Unity runtime, never through a Python service. Treat it as real-time code, and inspect the benchmark/reference implementations before replacing proven techniques.

## 3.5 External OSS isolation

Keep external OSS (RVC, VoxCPM2, and so on) behind project-owned adapters, wrappers, launchers, service interfaces, or conversion layers; do not leak its types or assumptions into unrelated modules. Avoid modifying upstream OSS. If a patch is needed, get user approval first and document the upstream version, the patch, why, the affected behavior, upgrade implications, and whether it can be removed later.

# 4. Module Boundaries

Modules by responsibility: Application, Project / Data, Avatar, Tracking, Voice, Audio, Capture, Stage, Video, Streaming, VoiceLab, ExternalServices, Diagnostics, UI. A module owns its internals; others use explicit interfaces, data contracts, commands, events, services, or runtime state. Avoid giant global managers, unnecessary singletons, and central managers created only for convenient cross-module access.

# 5. Cross-module Data

Pass project-owned representations across module boundaries, not external-library types, and keep them independent of model format, tracking library, voice engine, capture backend, and streaming provider. Examples: MediaPipe → Tracking Provider → `TrackingFrame` → Avatar; VRM/FBX → skeleton mapping → common avatar representation; RVC → `IVoiceConverter` → converted audio; capture backend → capture adapter → `IVideoCaptureSource`.

# 6. Capture Architecture

Capture acquires video only. The game's sound (a capture board's audio input, a program's sound) is an audio source of the Audio module, which takes it directly; the setup screen pairs it with the video (system design 12.16). Stage decides where captured video is shown, Video produces the final output, then Streaming / Recording. Never connect a capture implementation directly to the encoder. Keep backend details such as DXGI Desktop Duplication behind the capture abstraction.

# 7. Stage and Camera Architecture

Core systems live in the persistent application context. Stage content loads separately and does not own the application lifecycle. The main streaming camera is application-owned: a stage may provide camera points, avatar spawn points, lights, effects, and display surfaces, but not redefine the camera lifecycle. Diagnostic cameras must never become the streaming output.

# 8. External Service Management

External services and processes go through project-owned lifecycle management (availability, startup, already-running detection, compatibility, ownership, ports, health, readiness, shutdown, failure state); feature modules do not start or stop processes themselves. Long-running services and one-shot processes are different lifecycle categories. Treat a process the application started differently from a compatible one already running, and never terminate a process the application does not own.

# 9. Python Development

Develop with native Python + venv and locked dependencies; Docker is never the only path. Each Python component defines its Python version, dependencies, locked versions, external OSS version or commit, setup procedure, and a health check or validation. Do not rely on the global Python environment; isolate environments with incompatible dependencies.

# 10. Python Distribution

End users never install Python, create or activate a venv, run pip, or resolve dependencies. Distribution uses build-generated runtime packages (source + Python version + locked dependencies + project code → build → runtime package), except components built on the user's PC by design: Voice Lab's training environment is built at activation from a manifest and lock with pinned hashes, without user involvement (system design 13.4). Choose the packaging per component (standalone bundle, portable/embedded Python, directory-based runtime for large ML stacks such as PyTorch/CUDA); a single file is not always best. Keep models and datasets separate from runtime packages where appropriate. Packages are version-identifiable and diagnosable; details belong in the detailed design.

# 11. Repository Structure

The product repository is `virtual-vessel-studio/` (the local directory name may differ, such as `VirtualVesselStudio`); paths here are relative to its root.

- `unity/`: the Unity application; project root `unity/VirtualVesselStudio/` (`Assets/`, `Packages/`, `ProjectSettings/`).
- `native/`: project-owned native Windows code and plugins.
- `services/`: project-owned Python services, adapters, wrappers, launchers. Do not copy whole third-party repositories here without a design reason.
- `tools/`: development, build, setup, conversion, and maintenance tooling.
- `tests/`: tests that do not belong to one component. Unity performance tests live in each module's `Tests/Performance/` assembly; `tests/performance/` holds hardware CI scripts, baselines, and result history.
- `docs/`: documentation, structured by architecture responsibility.
- Root files: `CLAUDE.md`, `README.md`, `.editorconfig`, `.gitignore`, `.gitattributes`, `.github/`.

Historical benchmarks and prototypes do not belong here (section 12). Do not create directories or abstraction layers only for appearance.

# 12. External Benchmarks and Prototype References

Reference snapshots outside the repository (not necessarily Git repositories; their history does not matter; never copy them in):

- `E:\VirtualVessel\benchmarks\VCBM`: VoxCPM voice generation driven from Unity (branch main); RVC with ONNX export of ContentVec, RMVPE, and RVC v2 and their inference with Unity Inference Engine on the GPU, converting WAV files in chunks (branch feature/rvc). The user confirmed real-time conversion within 200 ms in a prototype; that real-time code is not in this snapshot.
- `E:\VirtualVessel\benchmarks\GameCaptureUnityPlugin`: capture-board video and audio input into Unity.
- `E:\VirtualVessel\benchmarks\SubScreenCapture`: sub-monitor capture with DXGI Desktop Duplication.
- `E:\VirtualVessel\benchmarks\Voom`: MediaPipe-based 3D tracking applied to an avatar. Temporary; remove from this list once the product Tracking → Avatar path is mature.

Inspect them when relevant for proven algorithms, latency, threading, buffering, allocation, native interop, GPU/CPU transfers, copies, device I/O, error handling, and past results. Adapt validated techniques to the current architecture rather than copying. When replacing a technique a benchmark proved, give the reason and run a comparable benchmark when practical. If a benchmark is unavailable, say it was not inspected; never invent its contents.

# 13. Standard Development Workflow

For substantial changes:

1. **Understand**: goal, scope, non-goals, affected modules, acceptance criteria.
2. **Read**: this file, the relevant system design sections themselves (not only the module's detailed design), detailed design, and decisions. Before implementing, report which system design sections were read and the constraints they set.
3. **Inspect the implementation**: interfaces, contracts, lifecycle, tests, diagnostics, configuration, persistence.
4. **Inspect references** for performance-sensitive or historically validated work (section 12).
5. **Plan**: files, interfaces, tests, performance and migration risks, documentation.
6. **Detailed design** when the work adds meaningful module behavior (section 14).
7. **Implement** the smallest coherent change; no unrelated refactoring.
8. **Build and test**: compile, unit, integration, Unity, native, Python, and benchmarks as relevant.
9. **Self-review** the whole diff: architecture, boundaries, API surface, correctness, errors, cleanup, cancellation, diagnostics, security, privacy, performance, tests, documentation. Also check whether the code is getting harder to change: large files, constructors and methods with many parameters, the same computation in several places, values only passed through. Report the findings (section 37) and propose a cleanup before the next step when it would make the next change cheaper; do not wait for the user to notice.
10. **Update documentation** in Japanese and English.
11. **Report** (section 37).

# 14. Detailed Design Policy

For substantial module work, create or update `docs/<lang>/detailed-design/<module>.md`, normally covering: purpose, responsibilities, boundaries, main classes and interfaces, public API, data models and contracts, state and lifecycle, sequences, threading/async, configuration, storage, errors and recovery, logging and diagnostics, testing, performance, directory/namespace, open issues. Describe module-level decisions; do not pre-design private methods or duplicate the source.

# 15. C# Coding Style

Follow the .NET Runtime coding style (<https://github.com/dotnet/runtime/blob/main/docs/coding-guidelines/coding-style.md>); `.editorconfig` is the machine-readable form. Four spaces, no tabs; Allman braces; explicit accessibility; `System.*` usings first; keywords (`int`, `string`, `float`); `nameof(...)`. Fields: `_camelCase` for private/internal instance, `s_camelCase` for static, `t_camelCase` for thread-static. No module-specific conventions. Use only language features and APIs the Unity project supports.

## 15.1 Functions without side effects

Write functions whose result depends only on their arguments.

- Computation, decisions, parsing, and formatting go in pure functions, usually `static`; test them directly with plain inputs and outputs.
- Keep side effects (file and network I/O, logging, events, clocks, random values) and state changes in thin outer methods.
- Do not read mutable fields or shared scratch buffers inside a computation; pass values in. Do not modify arguments to return a result; return a new value.
- Classes meant to hold state (a service's setting, a queue, a cache) may; isolate the state and keep the computations around it pure.
- Exception for measured performance in real-time paths (section 23), such as reusing a caller's buffer; explain it in a comment.

# 16. Source Code Language

Everything developer-facing in source is English: identifiers, comments, XML docs, TODO/FIXME, test names and descriptions, assertion messages, developer exception messages, logs, diagnostics. No Japanese comments. Comments explain why (non-obvious techniques, constraints, performance, lifecycle, compatibility), not what the code obviously does. User-facing text is not developer text: it comes from localization resources, never hardcoded in logic.

# 17. Native C/C++ Code

Use native code for Windows APIs, performance, device access, and Unity native integration (Direct3D, DXGI, capture devices, native audio/video). Keep it behind narrow managed interfaces and do not leak native ownership into unrelated modules. Watch ownership, lifetime, COM release, thread shutdown, synchronization, buffer ownership, copies, device loss, and failure cleanup. Inspect the relevant benchmark before changing proven native hot paths.

# 18. Unity Rules

Version-control `Assets`, `Packages`, `ProjectSettings`, and `.meta` files; never treat `Library`, `Temp`, `Logs`, or `UserSettings` as source, and do not commit generated IDE files. Do not change the editor version in unrelated work. Do not put unrelated responsibilities in MonoBehaviours for convenience; separate domain logic, application logic, Unity lifecycle integration, and presentation where practical.

# 19. UI Rules

Before building or changing UI, read `docs/<lang>/ui/design-system.md`, `components.md`, and `ui-guidelines.md`, and open `docs/assets/ui/styleboard.html` in a browser. Use only the design tokens defined there, and keep the documents and the styleboard in sync when tokens or components change. Never convey status by color alone; pair it with a shape icon and text. Prefer UI Toolkit. Never hardcode user-facing text: use the project's per-language string tables (`docs/<lang>/detailed-design/ui-foundation.md`), not the Unity Localization package; support at least Japanese and English. Reuse project components; keep setup workflows apart from live workflows; never expose developer details in normal UI.

Significant UI changes need visual review: spacing, alignment, hierarchy, localization and text length, overflow, enabled/disabled, loading and error states, dark and light backgrounds, color-vision checks (red–green, blue–yellow, gray), and keyboard-only operation.

# 20. Logging and Diagnostics

Users get understandable problems, recovery guidance, and actionable status; developer diagnostics get enough technical context, with version information where relevant. Never log passwords, API keys, OAuth tokens, stream keys, credentials, or other secrets, and do not log private audio or video content by default. Avoid high-frequency logging in frame, audio, tracking, capture, and rendering loops; prefer state changes, rate limiting, aggregated repeats, and developer trace modes.

# 21. Error Handling

Degrade gracefully: a Voice Lab or Python failure must not prevent streaming with prepared assets, and a module that can enter a degraded or unavailable state must not crash the application. External process failures give useful diagnostics. Never hide exceptions without explanation, and always clean up resources after failure. CRUD operations follow system design 6.31: they return `CrudResult` / `CrudResult<T>` and only report a failure; the caller decides how to handle it. Exceptions in CRUD are for bugs only.

# 22. Testing Rules

New behavior needs tests, and bug fixes need regression tests when practical, at the right level (unit, integration, system, performance), testing behavior and contracts rather than trivial details. Important integration paths include Tracking → Avatar, Voice → Audio, Capture → Stage, Capture Audio → Audio, Audio → Streaming, Project → Runtime, and Voice Lab → External Service. Never claim a test ran when it did not; for a required test that could not run, state what, why, and the remaining risk.

# 23. Performance Rules

Treat as performance-sensitive unless proven otherwise: audio callbacks, real-time voice conversion, tracking, capture, video transfer, rendering, encoding, native interop. In hot paths avoid unnecessary allocations, garbage, blocking calls, locks, copies, CPU/GPU transfers, file and network access, and logging. Do not optimize blindly: measure before and after meaningful changes. Benchmarks are evidence, not architecture: preserve the behavior they proved while adapting the implementation.

# 24. Resource Lifetime

Manage the lifetime of native handles, COM objects, GPU resources, textures, audio and capture devices, processes, services, files, sockets, and cancellation tokens explicitly, with clear initialization and shutdown. Support cancellation for long operations when practical, and do not let background tasks outlive their owner.

# 25. Project Data and Compatibility

Project files, profiles, configuration, and persistent data are user assets. Version schemas explicitly, migrate when appropriate, keep backward compatibility where practical, and document breaking changes; an intentional compatibility break needs user approval. Never silently discard unknown or old data because the current code does not recognize it.

# 26. Security and Privacy

Do not commit, log, or hardcode secrets or credentials; do not expose private user media unnecessarily; do not terminate unrelated user processes; do not trust a local service based only on an open port (validate its identity when applicable). Treat downloaded and external components as dependencies with explicit versions and provenance. Security/privacy trade-offs need explicit consideration and may need user approval.

# 27. Documentation Rules

Documentation exists in Japanese and English with parallel paths (`docs/ja/...`, `docs/en/...`, same relative path per subject). When a document changes, update both and verify they say the same: decisions, interfaces, constraints, versions, paths, diagrams, behavior. Do not finish with one language unless the user grants a temporary exception. This file may stay English-only.

# 28. Documentation Synchronization

Documentation describes the implemented system. Update it when changing architecture, module responsibilities, interfaces, data contracts, persistent formats, external components, setup, packaging, user workflows, major UI behavior, or directory structure. Do not leave known drift for an unspecified later task; if it cannot be fixed now, report the mismatch.

# 29. Git Workflow

History reflects the actual development process, in small, reviewable, logically coherent steps.

## 29.1 Branch Policy

Long-lived branches (development workflow 6.1): `main` (releasable; `vX.Y.Z` tags only here) and `develop` (integration). Never do feature work directly on either. Before modifying any tracked file, check the current branch; on `main` or `develop`, first create a short-lived task branch from `develop`, whose PR targets `develop`. Exceptions: operations that do not change repository contents (repository settings, branch protection, labels, issues), and work the user explicitly says to do on `main` or `develop`. Documentation, `CLAUDE.md`, configuration, and structure changes are not exceptions.

`feature/tracking` is an integration branch for tracking, avatar motion, and hand work: task branches for that work start from it and their PRs target it; the user decides when it goes into `develop`.

PRs into `main` are only the release PR from `develop` (development workflow 21) and `hotfix/<task-name>` branches from `main` for urgent fixes to a released version (brought back into `develop` after release). Release PRs, hotfix PRs, and tags are user-controlled like any push (29.8).

Prefixes: `feature/`, `fix/`, `refactor/`, `docs/`, `chore/`, `hotfix/` (from `main` only), as in `feature/capture-source-abstraction`. One branch is one clearly defined task; split a task that grows too broad, and do not mix unrelated features, fixes, refactoring, or documentation.

## 29.2 Task Decomposition

Split substantial work into small logical steps, each with a clear purpose, an independently understandable and reviewable diff, isolatable failures, revertible without discarding unrelated work, and identifiable verification. For example: interface and contract tests → core implementation with unit tests → integration with integration tests → diagnostics → documentation. Each step includes its tests; do not defer all tests to the end. Small logical units, not meaninglessly tiny commits.

## 29.3 Commit Policy

Commit at verified logical checkpoints, one purpose per commit. Before committing: review `git status` and the diff, run the checks for that unit, confirm a usable intermediate state, stage only the intended files, review the staged diff. Never knowingly commit half-done edits, code that does not compile, or broken working behavior without an explicit reason.

## 29.4 Verification Before Commit

Run the smallest sufficient verification for the unit (compilation, unit, integration, EditMode, PlayMode, Python, native builds, manual checks, focused benchmarks), close to the step that could break it. If a check cannot run, record that before committing with the remaining risk. Never claim an unexecuted check passed.

## 29.5 Commit Size

Prefer several meaningful commits (such as `feat: add capture source contracts`, `feat: add game capture adapter`, `test: add capture lifecycle tests`) over one large `feat: implement capture module`, and avoid fragments like `fix typo`, `more changes`, `final fix`. History should show how the feature was built.

## 29.6 Commit Messages

English, with Conventional Commit prefixes where appropriate (`feat:`, `fix:`, `refactor:`, `test:`, `docs:`, `chore:`, `perf:`, `build:`, `ci:`), describing the logical result rather than the mechanical action.

## 29.7 Claude Code Commit Authority

Within a delegated implementation task, Claude Code may create local commits without asking each time, when a unit is complete, reviewed, verified, and useful as a checkpoint. Never commit temporary or broken states. Tell the user about known limitations, failed checks, or intentionally incomplete behavior in a commit.

## 29.8 Push Policy

Pushing is user-controlled: never `git push` (first or later pushes, force pushes, tags) without explicit approval. When ready, stop and report the branch, the commits to push with a short summary each, the verification performed, and known issues or unverified items, then wait for approval.

## 29.9 Prohibited Git Operations

Without explicit approval, never: force push (including `--force-with-lease`), rewrite history destructively, interactively rebase shared commits, delete remote branches or tags, `git reset --hard`, discard uncommitted user changes, overwrite unrelated user work, merge into `main`, or merge or close a PR. Do not use destructive operations to simplify implementation.

## 29.10 Final Branch Review

Before declaring a branch complete: review the whole diff against its base, confirm nothing unrelated is included, run the final tests and applicable performance checks, update both languages' documentation, remove temporary debug code, check for secrets and local paths, and review the commit history. Propose a cleanup if commits became confusing; never rewrite published history without approval.

# 30. Pull Requests

A PR is a completed, reviewable branch; task branches target `develop` (29.1). The description covers: Summary, Related issue, Design, Changes, Commits, Tests, Benchmarks, UI verification, Compatibility / Migration, Documentation, Remaining issues, and reflects only checks actually performed. Push, PR creation, and merge stay user-controlled unless delegated; Claude Code may prepare the title, description, branch summary, and verification summary before asking.

# 31. Changes Requiring User Approval

Get approval before: changing major architecture; moving major responsibilities between modules; adding a major external dependency; changing the Unity/runtime boundary; making Python required for streaming; making Docker required; patching external OSS; replacing a benchmark-proven approach without justification; breaking persistent data compatibility; materially changing security or privacy behavior; substantially changing a major user workflow; changing the core technology of an established subsystem; a major Unity upgrade. Explain what would change, why, alternatives, migration impact, and performance impact where relevant.

# 32. Decisions Claude Code May Make

Within the approved architecture and scope, decide without asking: private method structure, internal helpers and DTOs, local refactoring, test organization, small internal interfaces, naming within conventions, error handling, cancellation, internal state machines. Do not escalate trivial choices.

# 33. Changes to Existing Proven Code

Before rewriting working performance-sensitive code, understand it and what earlier benchmarks proved, identify its critical characteristics (threading, buffering, allocation, copies, SIMD, native calls, GPU/CPU boundaries, blocking, scheduling, latency), preserve the required behavior, and measure the replacement. Unconventional code may exist for measured reasons; do not call benchmark code obsolete because it looks unusual.

# 34. Refactoring

Refactor to improve maintainability, correctness, architecture, or testability, not for style. Do not combine large refactoring with unrelated features. Keep public behavior unless the task changes it, and verify performance-sensitive refactors did not regress. Show behavior did not change: when practical, run the old and new implementations on the same inputs and compare (the old one may live temporarily in a test, removed before committing), and state in the commit message and PR what was compared and how.

# 35. Dependency Policy

Do not add a dependency to avoid a little straightforward code. Before a substantial one, weigh maintenance, license, size, runtime cost, security, Unity and Windows compatibility, update policy, and OSS distribution; major dependencies need user approval. Pin versions where reproducibility matters; do not track upstream latest for critical components.

Project code is Apache-2.0 (`LICENSE`). A dependency, bundled component, or model must be distributable with Apache-2.0 code and the Unity runtime; no copyleft (GPL, AGPL) or non-commercial-only dependencies without explicit approval. The name "Virtual Vessel Studio" and its logos fall under `TRADEMARKS.md`, not the code license.

Record every third-party component in the SBOM `sbom/virtual-vessel-studio.cdx.json` (CycloneDX) in the same change that adds, updates, or removes it: anything beyond the language standard libraries and the OS, including Unity packages, bundled fonts and models, native libraries and runtimes, Python packages, external OSS, GitHub Actions, and build tools. Each entry has a version, a license, and a scope (`required` when distributed, `excluded` for development only). Repository checks fail when a Unity package, an `Assets/ThirdParty` folder, a GitHub Action, or a package of a `services/*/uv.lock` is missing or stale.

# 36. Completion Criteria

Compiling is not completion. Where applicable: implementation → build → tests → benchmark → self-review → documentation → final report. Skip irrelevant steps, but never skip required verification silently.

# 37. Completion Report

At the end of substantial work, report under these headings: **Changes**; **Design decisions** (and why); **Tests** (what ran and the results, and what did not run); **Benchmarks** (or why not applicable); **Documentation** (created or updated, ja/en in sync); **Complexity** (what the section 13 step 9 check found, cleanups proposed); **Remaining issues** (limitations, risks, follow-ups, deferred items).

# 38. General Principle

The repository is the project's long-term memory; do not rely on chat history for important decisions. Record decisions that affect future work in this file, the architecture documentation, detailed designs, decision records, tests, or configuration, so a future contributor or agent can learn from the repository what the system does, why it is built this way, what must not break, and how to verify a change.
