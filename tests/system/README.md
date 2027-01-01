# System test data

`seed/` is the application's data at the start of the automated system tests (system integration test
document, `docs/<lang>/testing/`). The tests and `tools/system-test/` copy it to a temporary folder and
start the application on the copy with `--app-data`, so nothing of the user's is read or written.

It differs from an empty folder in two things, as the tests must not use the PC's devices or the network:

- The audio profile has no microphone and no monitor output. A first start would choose the defaults of Windows.
- The automatic look for updates is off.
