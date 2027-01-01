# App Update Detailed Design

## 1. Purpose

Tell the user about a new full release and, once they choose it, do everything from the download to the replacement and the check that it started. System design 15.43 has the method, the threats and measures, and the remaining risks.

## 2. Responsibilities and Boundaries

| Part | Place | Role |
|---|---|---|
| `AppUpdateService` (`IAppUpdates`) | `Updates` | Checking, downloading, waiting, handing over to the updater |
| `AppReleases`, `ReleaseVersion`, `ReleaseHighlights` | same | Read GitHub's list, versions, and the main changes (pure functions) |
| `UpdateManifest`, `UpdateSignature`, `UpdateKeys` | same | `update.json`, its signature, the public keys accepted |
| `UpdatePackage`, `UpdateFolder` | same | Checking and unpacking the ZIP; the `.update` folder |
| `IUpdateSource` (`HttpUpdateSource`) | same | The network; replaced in tests |
| The updater (`VirtualVesselStudio.Updater.exe`) | `native/updater` | Waits for the application to end, replaces the files, checks the start, and puts the files back if it fails |
| `AppUpdateCard`, `AppUpdateDialog`, `AppNotices` | UI | The Card, the question, the notices (`ui/screens/setup.md` chapter 21) |
| `update-key.ps1`, `sign-release.ps1` | `tools/release` | Making the key, signing (development workflow 21.2) |

The assembly is `VirtualVessel.Updates` (it references only Core, Diagnostics, and ProjectData, and does not depend on Unity). The composition root (`ApplicationComposition.Updates.cs`) passes in when the application must not close, such as while streaming, as `IsBusy`. During a stream or a recording, `IsLive` refuses to begin an update at all; `IsBusy` is for one that starts after the update began, and for making a voice.

## 3. States

```mermaid
stateDiagram-v2
    None --> Checking
    Checking --> UpToDate
    Checking --> Available
    Checking --> Failed
    Available --> Downloading: the user chooses
    Downloading --> Waiting: checked and unpacked
    Waiting --> Restarting: not busy
    Downloading --> Available: canceled
    Waiting --> Available: canceled
    Downloading --> Failed
    Failed --> Downloading: again
```

- `AppUpdateStatus` never changes once made. The network and files are worked on in the background, and the screens read the status every 0.25 seconds. `IAppUpdates` is called from the main thread.
- A built application checks at startup and every 24 hours. The Editor checks only by hand (so that tests do not use the network); it cannot replace itself and points to the page.
- A failed automatic check (such as offline) goes only to the log, not to the user. A check by hand tells.
- A version is told about once per start. One chosen with "Skip this version" is not told about until the next version.

## 4. Reading the List

From the list at `/releases` (the newest 30), it takes the highest version with a `vX.Y.Z` tag that is neither a draft nor a pre-release and is newer than the current one. `/releases/latest` is not used, as it would return Voice Lab's components if one of those were published as a full release by mistake. URLs outside this repository are dropped. A version without all of the ZIP, `update.json`, and `update.json.sig` is only offered by its page.

## 5. Order of the Checks

1. Receive `update.json` and its signature (64 KB at most) and check the signature with any key of `UpdateKeys.Accepted`. The content is not read before that.
2. Check that the version is the one chosen, that the file name fits it, and that the size and SHA-256 are well formed.
3. Create an empty `.update` (which shows whether the folder can be written to), and check for free space of the ZIP, the unpacked files, and 200 MB.
4. Receive the ZIP, stopping past the size in `update.json`. Check its size and SHA-256.
5. Unpack it. Refuse paths that lead outside, invalid characters, and paths that are too long, and check that the files are exactly those of `package-files.txt`.

`update.json`:

```json
{
  "schemaVersion": 1,
  "version": "1.0.1",
  "package": "VirtualVesselStudio-v1.0.1-win-x64.zip",
  "size": 148897792,
  "sha256": "(lower-case hexadecimal, 64 characters)",
  "unpackedSize": 524288000
}
```

Unknown fields are ignored. Another `schemaVersion` than 1 is not used. When the form changes, one that old versions can read must stay.

## 6. Replacing

It happens in `.update` inside the application's folder. That is on the same drive, so files are only moved.

| Name | Content |
|---|---|
| `next/` | The new version, unpacked |
| `previous/` | The old version's files, taken out |
| `updater.exe` | A copy of the updater; the copy runs so that the updater itself can be replaced |
| `target.txt` | The version being installed, so that the next start knows how it went |
| `started.txt` | Written by the new version once it has started |
| `updater.log` | The updater's record; the next start copies it into the application's log |

1. On the main thread, the application asks `IsBusy`, then starts the updater and begins its normal shutdown. This is one piece of work, so no stream can begin in between. The updater is started through the shell, so it inherits none of the application's handles.
2. The updater waits up to 2 minutes for the application to end. If it does not, nothing is changed.
3. It moves the files in the current `package-files.txt` to `previous`, and those of `next` into the application's folder. A file in use is tried again for up to 10 seconds. A file that is in the way but not on the list is taken to be the user's, and the update stops. After a failure partway, everything is moved back in reverse.
4. It starts the new version and waits up to 3 minutes for `started.txt`. If the application ends before that, the old version is put back and started. If it still runs, it may only be slow, so it is left alone. Windows' message box for a damaged program is suppressed during the start, as it would hold everything up.
5. The application writes `started.txt` once all its services have started (`ApplicationBootstrap.ConfirmUpdate`), and also when it shows that the data folder is missing, which is not the new version's fault.
6. The application tries every 5 seconds to delete `.update`. While the updater runs, `updater.exe` cannot be deleted, and so the old version's files stay too.

## 7. Settings

`update-settings.json` (in the application's settings folder): `checkAutomatically` (true at first) and `skippedVersion`. Resetting "Settings" deletes it.

## 8. Errors

| `AppUpdateProblem` | Cause |
|---|---|
| `Connection` | GitHub not reached, the download broke off, or no data for 30 seconds |
| `NotTrusted` | The signature, version, size, SHA-256, or content does not fit |
| `Folder` | The application's folder cannot be written to, or a path is too long. The page is offered next |
| `DiskSpace` | Not enough free space |
| `Unexpected` | Anything else |

After any failure the current version is unchanged, `.update` is deleted, and the user can try again.

## 9. Tests

- `native/updater/tests`: replacing, putting back, files in use, a conflict with a user's file, a version that does not start, a damaged program, a slow start, and paths with Japanese and spaces. The real program runs too.
- `Updates/Tests`: the list, versions, signatures, manipulated and swapped ZIPs, an old manifest, waiting, canceling, and the outcome after the start.
- `UI/Tests/PlayMode/AppUpdateCardTests`: the Card, the notices, and the question.
- A person checks the signing and publishing at each release (development workflow chapter 21).
