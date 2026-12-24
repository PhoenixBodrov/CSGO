# Game and Feel CS2 Pack

Download the [portable universal installer](https://github.com/PhoenixBodrov/CSGO/releases/latest/download/GameAndFeelCS2Setup.exe).

Open it and choose the folder containing Steam.exe. It finds CS2 in your Steam libraries, including other drives. The installer checks the latest published pack version when opened. Press Install latest or Download update to download and verify that version. Close CS2 before installing.

The same installer reads future releases. Its filename has no pack version. The version shown in the window comes from GitHub. If all installed configs and loading hooks already match, the button shows Up to date. Unchanged files are not rewritten or backed up again. Changed files retain the existing restoration workflow, and personal text outside managed loading blocks is preserved.

Checking a version does not download the config package. Downloads happen when you press the action button. If GitHub cannot be reached, your installed files stay unchanged and Open logs remains available. The installer requires internet access to install the latest release. Playing the installed pack requires no external application, background service or GitHub account.

Steam launch options:

```text
-maxplayers_override 32 -console -condebug
```

Restart CS2 after changing these options. Open logs selects the actual `game/csgo/console.log` in File Explorer. NumPad 1 requests a restart and prints optional network diagnostics; Backspace performs no pack action. Live gameplay validation of the diagnostic commands remains pending.

See [the command guide](Commands.md) for all modes.

## Maintaining releases

Build with `powershell.exe -NoProfile -ExecutionPolicy Bypass -File build.ps1`, run the installer's `--self-test` against an isolated absolute folder, then run `python verify_modes.py`.

Build the release assets with `python release_bundle.py --version 3.6 --tag v3.6`. Use a new tag for each published revision. Upload `GameAndFeelCS2Setup.exe`, `GameAndFeelCS2Configs.zip`, `release.json` and `SHA256SUMS.txt` to the same GitHub release. The manifest URL always follows GitHub's latest published release. Keep releases immutable after publication; publish a new tag for changes.

The release manifest lists the version, config package URL and SHA256 hashes. The installer accepts packages only from this repository, verifies the archive and each config, and rejects unexpected paths or missing files before changing the game. It uses no embedded account token.
