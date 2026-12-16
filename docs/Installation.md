# Installation

This guide describes the installation and setup of the XR Claw system. It consists of two servers (OpenClaw and XR Claw) and the XR Claw client.

## Prerequisites

- A shell on the Mac: open `Terminal`. The XR Claw Server and the headset scripts need macOS.
- A working installation of `adb`. It is needed to deploy the XR Claw client app to the headset and is part of the [Android SDK Platform Tools](https://developer.android.com/tools/releases/platform-tools). Needed only when Unity is not installed (including Android Build Support - Android SDK), install it on Mac with `brew install --cask android-platform-tools`.
- Mac (tested with macOS 27.2.1, M2 Max with 32 GB RAM) with [Homebrew](https://brew.sh) installed for the XR Claw Server.
- XR Headset (tested with Meta Quest 3S) in [developer mode](https://developers.meta.com/vr/documentation/native/android/mobile-device-setup/) with USB debugging enabled.
- A machine for the OpenClaw Server, for example a virtual machine, with at least 3 GB of free disk and internet access (tested with Ubuntu 24.04)
- API access to an LLM endpoint with tool calling (OpenAI-compatible, Anthropic or Ollama), tested with DeepSeek v4.1


---

## OpenClaw

### 1. Prepare the OpenClaw Server
The XR Claw system is based on the open source assistant [OpenClaw](https://openclaw.ai). We recommend installing OpenClaw on a separate virtual machine running headless [Ubuntu](https://ubuntu.com/download) 24.04. 

* An easy way to set up and run a virtual machine with Ubuntu is Canonical's [multipass](https://canonical.com/multipass/install). Install multipass and afterwards start it with the name `openclaw` and open a shell with the following commands: 
    ```sh
    multipass launch 24.04 --name openclaw --cpus 4 --memory 4G --disk 10G
    multipass shell openclaw
    ```
* In the shell of the OpenClaw Server, update the system and install podman:
    ```sh
    sudo apt update && sudo apt upgrade -y
    sudo apt install podman -y
    ```
* Restart the OpenClaw Server after updating:
    ```sh
    multipass restart openclaw
    ```
* Optional, to use the OpenClaw Server from other user accounts on the same host: instances belong to the multipass daemon, so every user who is authenticated to it sees the same instances. Set a passphrase once as the first user (Multipass 1.14 or newer):
    ```sh
    multipass set local.passphrase
    ```
    Then run the following as each additional user and enter the passphrase:
    ```sh
    multipass authenticate
    ```
    Afterwards `multipass shell openclaw` works for them as well. Without a passphrase, only the already trusted client works and other users are rejected. Alternatively, skip multipass for them and add their SSH public keys to the instance, as described in step 2.

### 2. Enable SSH access to the OpenClaw Server
The XR Claw Server connects to OpenClaw using SSH. The following commands add the variables `GW_HOST` (the IP address of the OpenClaw Server), `GW_USER` and `GW_PORT` to `~/.zshrc`, so that they are also set in new terminals, and load them into the current one.
```sh
cat >> ~/.zshrc <<EOF
export GW_HOST=$(multipass info openclaw | awk '/IPv4/ {print $2}')
export GW_USER=ubuntu
export GW_PORT=22
EOF
source ~/.zshrc
```
If you do not use multipass, replace the values with those of your machine. If the IP address changes later, update `GW_HOST` in `~/.zshrc`.
Create and add an SSH key to the OpenClaw Server, so that the XR Claw Server can connect to it without a password. Just press return when asked for a passphrase, if access without password is desired.
```sh
ssh-keygen -t ed25519
```
```sh
multipass exec openclaw -- bash -c "echo '$(cat ~/.ssh/id_ed25519.pub)' >> ~/.ssh/authorized_keys"
```
Test the SSH connection to the OpenClaw Server:
```sh
ssh -p $GW_PORT $GW_USER@$GW_HOST true 
```

### 3. Install OpenClaw 
Detailed instructions for installation can be found on [OpenClaw's Website](https://openclaw.ai). Brief summary: Log into the OpenClaw Server using 
```sh
ssh -p $GW_PORT $GW_USER@$GW_HOST
``` 
or run a shell using multipass `multipass shell openclaw` and install OpenClaw in version 2026.10.10 with the following command:
```sh
curl -fsSL https://openclaw.ai/install.sh | bash -s -- --version 2026.10.10 --no-prompt --no-onboard
```

### 4. Configure OpenClaw
Download `xr-claw-openclaw-server-<version>.tar.gz` from the [releases page](https://github.com/fwoelk/momo/releases/latest).

Copy the install package to the OpenClaw Server, extract it and run its install script there. The script installs the `xrclaw` plugin and the agents of Momo, and configures the OpenClaw Server to use your LLM endpoint. The commands use the variables of step 2:
```sh
scp -P $GW_PORT xr-claw-openclaw-server-*.tar.gz $GW_USER@$GW_HOST:
ssh -t -p $GW_PORT $GW_USER@$GW_HOST "tar -xzf xr-claw-openclaw-server-*.tar.gz && cd xr-claw-openclaw-server-*/ && OPENCLAW_GATEWAY_SSH=$GW_USER@$GW_HOST:$GW_PORT ./install.sh"
```
The script asks for the base URL and the API key of your LLM endpoint; then pick a model from the list. To skip the questions, set `XRCLAW_MODEL_URL`, `XRCLAW_MODEL_API_KEY` and `XRCLAW_MODEL` on the OpenClaw Server ([details](../openclaw-server-package/README.md#model-endpoint)). On an Apple silicon Mac the OpenClaw Server is not x86_64, so the script warns about an untested system; that is expected.

The script ends with `Installation successful`. If the script fails, fix what it names and run it again.

### 5. Test OpenClaw
Test the OpenClaw Server by running the following commands:
```sh
ssh -f -o ExitOnForwardFailure=yes -L 18790:127.0.0.1:18789 ssh://$GW_USER@$GW_HOST:$GW_PORT sleep 10
ssh ssh://$GW_USER@$GW_HOST:$GW_PORT cat .openclaw/openclaw.json | python3 -c 'import json,sys; print(json.load(sys.stdin)["gateway"]["auth"]["token"], end="")' | sed 's/^/Authorization: Bearer /' | curl -fsS -H @- http://127.0.0.1:18790/v1/models
```
If installation was successful, it prints a list in JSON format that contains the two agents `openclaw/xrclaw` (demo) and `openclaw/xrclaw-dev` (for the Unity Editor and development builds), similar to
```json
{"object":"list","data":[{"id":"openclaw","object":"model","created":0,"owned_by":"openclaw","permission":[]},{"id":"openclaw/default","object":"model","created":0,"owned_by":"openclaw","permission":[]},{"id":"openclaw/main","object":"model","created":0,"owned_by":"openclaw","permission":[]},{"id":"openclaw/xrclaw","object":"model","created":0,"owned_by":"openclaw","permission":[]},{"id":"openclaw/xrclaw-dev","object":"model","created":0,"owned_by":"openclaw","permission":[]}]}
```

---

## XR Claw Server

### 1. Install the XR Claw Server

The XR Claw Server handles speech-to-text, text-to-speech, speaker recognition and voice emotion analysis. It runs on a Mac with Apple silicon (M-series chips). Download `xr-claw-server-<version>.tar.gz` from the [releases page](https://github.com/fwoelk/momo/releases/latest), then:

```sh
tar -xzf xr-claw-server-*.tar.gz && cd xr-claw-server-*/
./install-xr-claw-server.sh
```

The script installs `whisper-cpp` and `uv` with Homebrew after asking, downloads the speech models, takes the SSH target of the OpenClaw Server from `GW_USER`, `GW_HOST` and `GW_PORT` (step 2 of the OpenClaw part) or, if they are not set, asks for it (`user@host:port`), and fetches its token.

### 2. Start the XR Claw Server

In the same folder:

```sh
./start-xr-claw-services.sh --wifi
```

Incoming connections for python needs to be approved using the popup on first start.

It is running in the foreground and must be kept running. When no longer needed, it can be stopped with `CTRL+C`.

### 3. Start it at login (optional)

After the server has run once by hand, stop it with `CTRL+C` and switch autostart on:

```sh
./xr-claw-autostart.sh enable
```

From now on the XR Claw Server starts when you log in, in Wi-Fi mode, and is restarted if it fails. A service that exits or stops answering is restarted on its own, also after a start by hand ([details](operations/README.md)). If the OpenClaw Server is the Multipass VM `openclaw` on this Mac, the VM is started and restarted as needed.

- **Security:** in Wi-Fi mode the services stay open on every network the Mac joins, and whisper-server needs no token. `enable --cable` listens on this Mac only.
- **Firewall:** macOS asks whether a program may accept incoming connections, and nobody answers that for a background program. In Wi-Fi mode `enable` therefore adds the rules itself and asks for your password (`sudo`); `status` names a missing rule, for example after an upgrade of whisper-cpp or Python.
- `./xr-claw-autostart.sh status` shows which services answer; the log is `~/Library/Logs/xrclaw-server.log`.
- `stop` stops it until the next login or `start`; `disable` switches autostart off. The VM keeps running.
- The folder must not be in `Downloads`, `Desktop` or `Documents`. Run `enable` again after moving or upgrading it, or after changing the SSH target.
- It starts at login, not at boot. For a Mac nobody logs in to, turn on automatic login in System Settings.

---

## XR Claw client

* The headset and the Mac that runs the XR Claw Server must be on the same Wi-Fi network. Use a network you trust.
* Make sure the [XR Claw Server](#xr-claw-server) from the section above is running.
* Download the APK `XRClaw-<version>.apk` and the script `install-xr-claw-headset.sh` from the [releases page](https://github.com/fwoelk/momo/releases/latest) into one folder. Connect the headset with a USB-C cable and run (it needs `GW_USER`, `GW_HOST` and `GW_PORT`; without them it asks for the SSH target):
  ```sh
  bash install-xr-claw-headset.sh
  ```
* Accept **Allow USB debugging** in the headset when it asks. The script installs the app, copies the OpenClaw Server's token and the Wi-Fi address of the Mac to the headset. It does not start the app.
* Then unplug the cable, put on the headset and start the app via **Library → Unknown Sources → XR Claw**. Momo should greet you after a brief wait. Start it only while wearing the headset: started on an unworn headset, Momo can be silent.

## First steps
* Ask Momo to explain her capabilities, e.g. "What can you do?" or "What are your capabilities?". She will answer with a list of her skills and how to use them.
* Explore and experiment. 


## Uninstall

* Uninstall the OpenClaw server:
  ```sh
  ssh-keygen -R $GW_HOST
  multipass delete --purge openclaw
  ```
  or delete the machine you used.
* Remove the `GW_HOST`, `GW_USER` and `GW_PORT` lines from `~/.zshrc` (after uninstalling the OpenClaw Server).
* Uninstall the XR Claw Server from the Mac, in the folder of step 1 (stop the server first). The script asks what to delete: the models, the voiceprints, the settings, and `whisper-cpp` and `uv`:
  ```sh
  ./uninstall-xr-claw-server.sh
  ```
* Uninstall the XR Claw client from the headset, connected with the USB-C cable. Download `uninstall-xr-claw-headset.sh` from the [releases page](https://github.com/fwoelk/momo/releases/latest); it removes every installed release, or only the version you name (`bash uninstall-xr-claw-headset.sh v0.5.0`):
  ```sh
  bash uninstall-xr-claw-headset.sh
  ```
  Alternatively, delete the app in the headset's settings.


## Next steps

- [Unity Editor and development builds](developers/setup.md) (for developers, needs a clone)
- [Build the headset app yourself, or use it over Wi-Fi](agents/headset-deploy.md) (for developers)
- [How the OpenClaw Server and the XR Claw Server work](operations/README.md)

