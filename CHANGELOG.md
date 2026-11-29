# Changelog

## 1.4.2-beta.5

- Steam mode delays write-back for 10 minutes per closed file and retains directory listings for 30 minutes, mitigating premature remote moves and stale listings.
- Add Sync now for queued uploads after installation; retain existing upload-safe disconnect and cache preservation.
- Require a 112-file staged commit and hash verification test on the Windows local-backend mount before publication.
- Retain Beta 4 permissions and WinFsp 2.2. TeraBox-specific rename and zero-byte persistence limitations are not resolved or verified by the local test.

## 1.4.2-beta.4

- Upgrade the pinned signed WinFsp installer to 2.2 and enable its extended-attribute write compatibility option in Steam mode with scoped current-user and SYSTEM ACLs.
- Check that the selected cache can resize and write files, not just create them.
- Add an in-app allocation probe, opt-in redacted FUSE trace, and a Windows local-backend mount smoke test before release publication.
- Steam and TeraBox end-to-end allocation remain unverified; this is a candidate fix, not a compatibility guarantee.

## 1.4.2-beta.3

- Add visible Exit & disconnect, Force stop (keep cache), and Remove LocalDrive actions, also available from the tray.
- Allow explicit recovery of a stuck owned engine while retaining cached changes; extend the normal exit timeout.
- Run uninstall after the app exits, with optional confirmed local-data cleanup and scoped orphan-engine recovery. Do not delete external cache folders, shared runtimes or cloud files.
- Keep experimental Steam access enabled by default. Actual Steam installation and no-restart removal remain Windows test targets.

## 1.4.2-beta.2

- Enable experimental Steam service permissions by default, including automatic connection on startup.
- Keep the normal mount fallback available when disconnected. Steam installation remains unverified.

## 1.4.2-beta.1

- Keep normal mount mode as the default; make Steam service ACL access opt-in using the current Windows user SID and SYSTEM.
- Prevent elevated-session drive mounts that may not appear in ordinary File Explorer.
- Avoid automatically launching the app from elevated setup; show an explicit setup completion message.
- Keep the Steam-like file-operation probe. Actual Steam installation and TeraBox upload behavior remain unverified.

## 1.4.1

- Reapply theme colors after the WPF visual tree loads so dark mode styles the cards and their child controls correctly.
- Restore the existing notification-area window when LocalDrive is launched again, and preserve the real status message after reopening.
- Add a `--preview-ui` mode for checking settings without signing in or mounting a drive.
- Update the user guide and feature status with the preview and tray restore behavior.

## 1.4.0

- Stop bundling the WinFsp MSI in the setup EXE. Setup downloads the official installer only when WinFsp is absent and verifies its pinned hash and publisher signature before installation.
- Remove internal checkpoint and redundant project-brief files from the current GitHub tree; keep the developer checkpoint only in the local working copy.
- Clarify setup downloads and prerequisites in the user documentation.

## 1.3.9

- Improve light/dark theme contrast for secondary text, control borders, hover, selection, and disabled states.
- Clarify cache behavior, sign-in limitations, security/privacy, build steps, and the current verification boundary in the documentation.
- Add a security reporting policy and document that LocalDrive source currently has no license grant.

## 1.3.8

- Remove redundant TeraBox account preflight requests so the mount performs the account check once.
- Keep mount failure diagnostics to a safe category and standard error codes; do not write raw engine output.

See [GitHub Releases](https://github.com/RaghavSharma006/LocalDrive/releases) for downloadable installers and earlier release notes.
