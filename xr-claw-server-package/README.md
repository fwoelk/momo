# XR Claw Server

Speech-to-text, voice analysis, text-to-speech and the SSH tunnel to the OpenClaw Server, for a Mac with Apple silicon.

Before you start: [Homebrew](https://brew.sh) is installed, the OpenClaw Server is set up, and `ssh <user>@<host>` reaches it.

```sh
./install-xr-claw-server.sh                    # once: tools, models, Python packages, SSH target and token
./start-xr-claw-services.sh     # every time; keep it running
```

The start is done when it prints "The XR Claw Server is up and running". The first start downloads more models and takes longer.

- Headset over Wi-Fi: `./start-xr-claw-services.sh --wifi`
- XR Claw.app (the tray): open it in this folder; it shows the state in the menu bar, starts the services and pauses or stops them. `./install-xr-claw-server.sh` offers its Login Item; you switch it any time under System Settings > General > Login Items > Open at Login. That Login Item is the only start at login: it replaces the login LaunchAgent. Run the installer again after moving the folder.
- Autostart job (optional): `./xr-claw-autostart.sh enable`, in Wi-Fi mode unless `--cable`; it is the job the tray starts, and it no longer starts at login by itself, so run `enable` once more after this update (it needs `sudo` in Wi-Fi mode, so the tray opens a Terminal for it); `disable` switches it off, `status` shows the services. Run `enable` again after moving or upgrading the folder; it must not be in `Downloads`, `Desktop` or `Documents`.
- Another OpenClaw Server: delete `UserSettings/OpenClawSsh.txt` and run `./install-xr-claw-server.sh` again.
- Remove it from the Mac: `./uninstall-xr-claw-server.sh` asks what to delete (models, voiceprints, the certificate authority of Wi-Fi mode, settings, `whisper-cpp`, `uv` and `caddy`; after the XR Claw Installer also the headset app, the SSH key, the VM, `XR Claw.app` and the install folder).
- `--remote-browser` is for development and needs a clone of the repository.
