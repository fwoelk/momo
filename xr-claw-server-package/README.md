# XR Claw Server

Speech-to-text, voice analysis, text-to-speech and the SSH tunnel to the OpenClaw Server, for a Mac with Apple silicon.

Before you start: [Homebrew](https://brew.sh) is installed, the OpenClaw Server is set up, and `ssh <user>@<host>` reaches it.

```sh
./install-xr-claw-server.sh                    # once: tools, models, Python packages, SSH target and token
./start-xr-claw-services.sh     # every time; keep it running
```

The start is done when it prints "The XR Claw Server is up and running". The first start downloads more models and takes longer.

- Headset over Wi-Fi: `./start-xr-claw-services.sh --wifi`
- Start at login (optional): `./xr-claw-autostart.sh enable`, in Wi-Fi mode unless `--cable`; `disable` switches it off, `status` shows the services. Run `enable` again after moving or upgrading the folder; it must not be in `Downloads`, `Desktop` or `Documents`.
- Another OpenClaw Server: delete `UserSettings/OpenClawGatewaySsh.txt` and run `./install-xr-claw-server.sh` again.
- Remove it from the Mac: `./uninstall-xr-claw-server.sh` asks what to delete (models, voiceprints, settings, `whisper-cpp` and `uv`).
- `--remote-browser` is for development and needs a clone of the repository.
