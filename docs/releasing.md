# Publishing WattLedger

Pushing a **new** stable tag such as `v0.4.0` publishes a public release automatically once the checks pass. Use a reviewed commit and restrict who can create version tags in the repository settings. The separate rolling `nightly` prerelease keeps its existing schedule.

## Prepare the release

1. Set `Version` in `Directory.Build.props` to the intended three-part version. Add a matching section such as `## [0.4.0] - YYYY-MM-DD` to `CHANGELOG.md`. The workflow uses the section body and falls back to `## [Unreleased]` only when the version heading is absent.
2. Run `python3 -B tools/test_release_notes.py` and preview the text with `python3 tools/release_notes.py v0.4.0`, substituting the intended tag. Invalid tags, mismatched versions, duplicate headings and empty notes stop publication.
3. Merge the reviewed changes. To rehearse packaging, run **Actions → package → Run workflow** on the intended commit's branch. Download `release-bundle` and inspect the four self-contained x64 ZIPs, the Debian package and `checksums.txt`. A manual package run cannot publish a release.
4. When ready to publish, create a lightweight or annotated tag on the reviewed commit and push that one tag. For example, with the reviewed commit checked out:

   ```sh
   git tag -a v0.4.0 -m "WattLedger 0.4.0"
   git push origin refs/tags/v0.4.0
   ```

## Checks and retries

The release workflow runs the Windows and Linux solution tests, publishes both CLI and desktop builds, exercises Linux startup under Xvfb, checks Debian metadata, restores executable permissions for Linux ZIPs, and hashes the final downloads. Pull requests changing the release workflows, release scripts, changelog or project version preview the proposed release notes and rehearse packaging with read-only permissions. Run `python3 -B tools/release_notes.py --preview` locally for the same preview.

Only the publishing job has `contents: write`. It checks the transferred files and resolves the tag again before creating the release. It uses the repository's built-in token. The GitHub CLI uploads all files before making the release public.

Re-run failed jobs from the original tag run. If the seven-day bundle or changelog artifacts expired, re-run all jobs. An existing stable release is left untouched. If a draft or prerelease already claims the tag, inspect it before retrying. A moved or deleted tag cannot be published by the original run. Publish corrections under a new version.

## Windows installer from an existing ZIP

The v0.4.0 installer was added after the original release. It packages the exact desktop executable, MIT license, third-party notices and font licenses from the Windows desktop ZIP. It does not include the CLI. The existing tag workflows produce the ZIPs and Debian package. Use this separate step for the installer.

Use NSIS 3.10 with the AMD64 Unicode target. On Linux, run these commands from the repository root with the release ZIP and its original checksum list in a fresh `artifacts/input` directory. Match the version to the ZIP.

```sh
(cd artifacts/input && grep '  wattledger-desktop-win-x64.zip$' checksums.txt | sha256sum -c -)
unzip artifacts/input/wattledger-desktop-win-x64.zip -d artifacts/desktop
makensis -INPUTCHARSET UTF8 -DVERSION=0.4.0 \
  -DPAYLOAD="$PWD/artifacts/desktop" \
  -DOUTPUT="$PWD/artifacts/wattledger-setup-win-x64.exe" packaging/windows/setup.nsi
(cd artifacts && sha256sum wattledger-setup-win-x64.exe)
```

Check that the installer opens in English and Simplified Chinese, adds one Start menu shortcut and launches the app. Compare the installed executable with the ZIP. Test reinstall and uninstall from a disposable Windows user profile with sample history. The installer and uninstaller accept `/S` for unattended tests. A silent installation skips launching the app. Keep the existing ZIP available and include the new checksum when attaching the installer to the same release.
