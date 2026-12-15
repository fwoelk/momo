# Releasing

Releases are git tags `vX.Y.Z` on `main` with a GitLab release that carries the headset APK. The app's version is `git describe` (#122), so build only from the tagged commit with a clean tree, or the APK says `-dirty` or `-N-g<hash>`.

1. Move `[Unreleased]` entries of `CHANGELOG.md` under the new version and date; add the compare link at the bottom.
2. Set `bundleVersion` and `AndroidBundleVersionCode` in `ProjectSettings/ProjectSettings.asset`.
3. Commit, push `main`, then `git tag -a vX.Y.Z -m "Release vX.Y.Z"` and `git push origin vX.Y.Z`.
4. Close the Editor and run `tools/deploy-headset.sh --release --build-only` (about 6 minutes cold, run it in the background). A stale build cache can make the APK hang at the app's start: see [headset-deploy.md](headset-deploy.md), "App stops at `XR_SESSION_STATE_READY`". The log line `[HeadsetBuild] Succeeded: APK Builds/XRClaw-vX.Y.Z.apk ...` names the version, and the package id of the APK is `de.hawkiel.xrclaw.vX_Y_Z` (#229).
5. The release upload (`glab release create <tag> <apk>`) fails with 413 for the 57 MB APK. Upload it to the generic package registry instead: `glab api -X PUT projects/:id/packages/generic/xr-claw/X.Y.Z/XRClaw-vX.Y.Z.apk --input Builds/XRClaw-vX.Y.Z.apk` (the name in the URL is the file name). Then `glab release create vX.Y.Z --notes-file <notes> --assets-links '[{"name":"XRClaw-vX.Y.Z.apk","url":"<project url>/-/package_files/<file id>/download","link_type":"package"}]'`, the notes being the version's changelog section, and the file id from `projects/:id/packages/<package id>/package_files`. Set `direct_asset_path=/XRClaw-vX.Y.Z.apk` on the link (`PUT projects/:id/releases/vX.Y.Z/assets/links/<link id>`; send `name=XRClaw-vX.Y.Z.apk` with it, or GitLab answers 400), so the download is `<project url>/-/releases/vX.Y.Z/downloads/XRClaw-vX.Y.Z.apk`.
6. Deploy the persona core and the OpenClaw plugin of the tag to the demo agent, with the tunnel of `./start-xr-claw-services.sh` running: `tools/deploy-agent.sh --tag vX.Y.Z openclaw/xrclaw`. A release app talks to that agent (ADR 0026), so it now has the release's persona. The shared plugin also goes to `xrclaw-dev`; give the dev agent the working tree's plugin again with `tools/deploy-agent.sh --plugin openclaw/xrclaw-dev`.
7. Install it and check that the status window title shows the version: `tools/deploy-headset.sh --no-build --apk Builds/XRClaw-vX.Y.Z.apk`. Its package id is new to the headset, so it installs next to the dev app and older releases, and the script pushes the token to it.
8. Update the packages of both servers, on the tag with a clean tree: `tools/build-openclaw-server-package.sh` writes `dist/xr-claw-openclaw-server-vX.Y.Z.tar.gz` (ADR 0030) and `tools/build-xr-claw-server-package.sh` writes `dist/xr-claw-server-vX.Y.Z.tar.gz` (the names are `git describe`). Each removes its previous package from `dist/` and stops on a secret (`tools/package.sh`). Commit `dist/` and push `main`; step 10 can tag that commit. Attach both tarballs, `tools/install-xr-claw-headset.sh` and `tools/uninstall-xr-claw-headset.sh` to the release like the APK in step 5, and to the GitHub release too ([publish-github.md](publish-github.md)).
9. Check [Installation.md](../Installation.md) against the release: every file it asks for is on the GitLab and the GitHub release (the two tarballs, the APK, `install-xr-claw-headset.sh` and `uninstall-xr-claw-headset.sh`), and its version examples are not older than the release.
10. Start the next version: tag the first commit after the release `vX.Y.dev` with the next version (`git tag -a v0.5.dev -m "v0.5.dev"` after v0.4.0) and push the tag. Builds from then on are called `v0.5.dev-<commits>-g<hash>`; without the tag they would be `v0.4.0-<commits>-g<hash>`, like a later state of the release. Tag a commit on a branch that is about to be merged, not the release commit itself: with two tags on it, `git describe` would call the release `v0.5.dev`. A branch gets the new name when it merges `main`.

## Release candidate

Rehearse a release with a tag `vX.Y.Z-rc1` before the real one. The headset build accepts it (it needs only a leading `vX.Y.Z`), names the APK `XRClaw-vX.Y.Z-rc1.apk` and gives it the release's package id `de.hawkiel.xrclaw.vX_Y_Z`, so the final release later replaces it on the headset. Everything it creates can be deleted. Rehearse on `main` with all changes for the release merged.

**Locally, nothing published:**

1. `git tag -a vX.Y.Z-rc1 -m "Release candidate vX.Y.Z-rc1"`, not pushed.
2. Close the Editor, `tools/deploy-headset.sh --release --build-only`: `Builds/XRClaw-vX.Y.Z-rc1.apk`.
3. `tools/build-openclaw-server-package.sh --output <scratch dir>` and `tools/build-xr-claw-server-package.sh --output <scratch dir>`: the two tarballs of `vX.Y.Z-rc1` there; `dist/` stays as it is.
4. With a headset: `tools/deploy-headset.sh --no-build --apk Builds/XRClaw-vX.Y.Z-rc1.apk`; the status window title shows `vX.Y.Z-rc1`.
5. Run [Installation.md](../Installation.md) with the rc's files (both tarballs, the APK, the two headset scripts) in place of the downloads from the release page: the OpenClaw Server on a fresh VM, the XR Claw Server on a Mac, the headset.
6. Undo: `git tag -d vX.Y.Z-rc1`.

**Also the download locations, on GitLab:**

1. `git push origin vX.Y.Z-rc1`.
2. Upload the APK and the tarballs as in step 5 above, under the package version `X.Y.Z-rc1`.
3. Create the release as in step 5 with `--released-at` in the future (`glab release create vX.Y.Z-rc1 --released-at 2099-01-01T00:00:00Z ...`): GitLab shows it as an upcoming release, not as the latest.
4. Download the files the way users do, from the release page, and check that the names match the ones Installation.md asks for.
5. Undo, in this order: `glab release delete vX.Y.Z-rc1`; delete the package `X.Y.Z-rc1` (Deploy > Package registry, or `glab api -X DELETE projects/:id/packages/<package id>`); `git push origin :refs/tags/vX.Y.Z-rc1` and `git tag -d vX.Y.Z-rc1`.

**Release steps the rehearsal leaves out:** 1 and 2 (no changelog or ProjectSettings commit), 6 unless the rc is meant to run against the demo agent (it changes the agent of every release app), the commit of `dist/` in 8, the check of the guide in 9, and 10.
