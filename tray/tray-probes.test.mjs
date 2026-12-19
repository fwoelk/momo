// Tests for the probe parsers of the XR Claw Tray (#396): command output in, observation out.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { uninstallFromOutput, releaseFromGithub, headsetAppsFromPm, headsetAppName, versionNamesFromDumpsys, serverFromPorts, modeFromLsof, httpsUpFromLsof, httpsPortFromText, vmFromMultipass, headsetFromAdb, gatewayFromCurl, gatewayHostFromSsh } from './tray-probes.mjs';

test('server is running when all ports answer, stopped when none, failed when some (including Caddy in Wi-Fi mode)', () => {
  const all = { 8080: true, 8090: true, 8100: true, 18789: true };
  const none = { 8080: false, 8090: false, 8100: false, 18789: false };
  assert.equal(serverFromPorts(all), 'running');
  assert.equal(serverFromPorts(none), 'stopped');
  assert.equal(serverFromPorts({ ...all, 8090: false }), 'failed');
  assert.equal(serverFromPorts(all, { wifi: true, httpsOpen: true }), 'running');
  assert.equal(serverFromPorts(all, { wifi: true, httpsOpen: false }), 'failed');
  assert.equal(serverFromPorts(none, { wifi: true, httpsOpen: false }), 'stopped');
  assert.equal(serverFromPorts(none, { wifi: true, httpsOpen: true }), 'failed');
});

test('mode is Wi-Fi when Caddy listens on the HTTPS port or when Wi-Fi is configured in LaunchAgent, cable on loopback only', () => {
  const loopbackWhisper = 'whisper-s 1 u IPv4 TCP 127.0.0.1:8080 (LISTEN)';
  assert.equal(modeFromLsof(`${loopbackWhisper}\ncaddy 2 u IPv6 TCP *:18443 (LISTEN)`), 'wifi');
  assert.equal(modeFromLsof(`${loopbackWhisper}\ncaddy 2 u IPv6 TCP [::]:18443 (LISTEN)`), 'wifi');
  assert.equal(modeFromLsof(`${loopbackWhisper}\ncaddy 2 u IPv4 TCP 127.0.0.1:18443 (LISTEN)`), 'wifi');
  assert.equal(modeFromLsof(`${loopbackWhisper}\ncaddy 2 u IPv4 TCP 192.168.4.21:18443 (LISTEN)`), 'wifi');
  assert.equal(modeFromLsof(`${loopbackWhisper}\ncaddy 2 u IPv6 TCP *:24443 (LISTEN)`, 24443), 'wifi');
  assert.equal(modeFromLsof(`${loopbackWhisper}\ncaddy 2 u IPv6 TCP *:18443 (LISTEN)`, 24443), 'cable');
  assert.equal(modeFromLsof(loopbackWhisper), 'cable');
  assert.equal(modeFromLsof(loopbackWhisper, 18443, 'wifi'), 'wifi');
  assert.equal(httpsUpFromLsof(loopbackWhisper, 18443), false);
  assert.equal(httpsUpFromLsof(`${loopbackWhisper}\ncaddy 2 u IPv6 TCP *:18443 (LISTEN)`, 18443), true);
  assert.equal(modeFromLsof('', 18443, 'cable'), 'cable');
  assert.equal(modeFromLsof(''), 'unknown');
});

test('HTTPS port probe parses valid ports and defaults to 18443', () => {
  assert.equal(httpsPortFromText('18443\n'), 18443);
  assert.equal(httpsPortFromText('24443'), 24443);
  assert.equal(httpsPortFromText(''), 18443);
  assert.equal(httpsPortFromText('not-a-port'), 18443);
  assert.equal(httpsPortFromText('0'), 18443);
  assert.equal(httpsPortFromText('70000'), 18443);
});

test('the VM is local when Multipass has it at the gateway host, or had it there when stopped', () => {
  const info = 'Name: openclaw\nState: Running\nIPv4: 192.168.64.5\n';
  assert.deepEqual(vmFromMultipass(info, '192.168.64.5', ''), { vmLocal: true, vm: 'running', vmIp: '192.168.64.5' });
  assert.equal(vmFromMultipass(info, '10.0.0.1', '').vmLocal, false);
  const stopped = 'Name: openclaw\nState: Stopped\nIPv4: --\n';
  assert.deepEqual(vmFromMultipass(stopped, '192.168.64.5', '192.168.64.5\n'), { vmLocal: true, vm: 'stopped', vmIp: '192.168.64.5' });
  assert.equal(vmFromMultipass('', '192.168.64.5', '').vmLocal, false);
});

test('a headset is connected when adb lists a device', () => {
  assert.equal(headsetFromAdb('List of devices attached\n2G0YC1 device\n'), true);
  assert.equal(headsetFromAdb('List of devices attached\n\n'), false);
  assert.equal(headsetFromAdb('2G0YC1 unauthorized\n'), false);
});

test('the gateway runs on any HTTP answer, is starting on a timeout, and failed on a refusal', () => {
  assert.equal(gatewayFromCurl('200 0'), 'running');
  assert.equal(gatewayFromCurl('503 0'), 'running');
  assert.equal(gatewayFromCurl('000 28'), 'starting');
  assert.equal(gatewayFromCurl(''), 'starting');
  assert.equal(gatewayFromCurl('000 52'), 'failed');
  assert.equal(gatewayFromCurl('000 7'), 'failed');
});

test('the gateway host is read from the SSH target, with or without scheme and port', () => {
  assert.equal(gatewayHostFromSsh('felix@192.168.64.5\n'), '192.168.64.5');
  assert.equal(gatewayHostFromSsh('ssh://felix@host.example:2222\nsecond line@other'), 'host.example');
  assert.equal(gatewayHostFromSsh(''), '');
});

test('a restarting VM is starting, not failed', () => {
  const info = 'State:          Restarting\nIPv4:           192.168.64.2\n';
  assert.equal(vmFromMultipass(info, '192.168.64.2', '').vm, 'starting');
});

test('the headset apps are the release versions, oldest first, then dev; the old id and other packages are left out', () => {
  const pm = 'package:de.hawkiel.xrclaw.v0_10_0\r\npackage:de.hawkiel.xrclaw.v0_5_0\r\npackage:de.hawkiel.xrclaw.dev\r\npackage:de.hawkiel.xrclaw\r\npackage:com.other.app\r\n';
  assert.deepEqual(headsetAppsFromPm(pm), ['v0.5.0', 'v0.10.0', 'dev']);
  assert.deepEqual(headsetAppsFromPm('package:de.hawkiel.xrclaw.dev\n'), ['dev']);
  assert.deepEqual(headsetAppsFromPm('package:de.hawkiel.xrclaw\n'), []);
  assert.deepEqual(headsetAppsFromPm(''), []);
  const versions = { 'de.hawkiel.xrclaw.v0_5_0': 'v0.5.0-3-gabc1234', 'de.hawkiel.xrclaw.dev': 'v0.6.0-rc1-30-g95b3724' };
  assert.deepEqual(headsetAppsFromPm('package:de.hawkiel.xrclaw.v0_5_0\npackage:de.hawkiel.xrclaw.dev\n', versions), ['v0.5.0-3-gabc1234', 'dev v0.6.0-rc1-30-g95b3724']);
  assert.deepEqual(headsetAppsFromPm('package:de.hawkiel.xrclaw.v0_5_0\npackage:de.hawkiel.xrclaw.v0_5_2\n', versions), ['v0.5.0-3-gabc1234', 'v0.5.2']);
  assert.deepEqual(['v0.5.0-3-gabc1234', 'v0.5.2', 'dev v0.6.0-rc1-30-g95b3724', 'dev'].map(headsetAppName), ['v0.5.0', 'v0.5.2', 'dev', 'dev']);
  const dump = '== de.hawkiel.xrclaw.v0_5_2\r\n    versionCode=7 minSdk=32\r\n    versionName=v0.5.2\r\n== de.hawkiel.xrclaw.dev\r\n    versionName=v0.6.0-rc1-30-g95b3724-dirty\r\n';
  assert.deepEqual(versionNamesFromDumpsys(dump), { 'de.hawkiel.xrclaw.v0_5_2': 'v0.5.2', 'de.hawkiel.xrclaw.dev': 'v0.6.0-rc1-30-g95b3724-dirty' });
  assert.deepEqual(versionNamesFromDumpsys('Unable to find package'), {});
});

// --- Check for Updates (#453, ADR 0036) ---------------------------------------------------------------------------

// GitHub's answer to /repos/fwoelk/momo/releases/latest, trimmed to the fields that matter, with a DMG and an APK asset.
const latestRelease = JSON.stringify({
  html_url: 'https://github.com/fwoelk/momo/releases/tag/v0.6.0',
  tag_name: 'v0.6.0', name: 'XR Claw v0.6.0', draft: false, prerelease: false,
  assets: [
    { name: 'XRClaw-v0.6.0.apk', browser_download_url: 'https://github.com/fwoelk/momo/releases/download/v0.6.0/XRClaw-v0.6.0.apk' },
    { name: 'XRClaw-v0.6.0.dmg', browser_download_url: 'https://github.com/fwoelk/momo/releases/download/v0.6.0/XRClaw-v0.6.0.dmg' },
  ],
});

test('the latest GitHub release gives its version, the DMG to download and the release page', () => {
  assert.deepEqual(releaseFromGithub(latestRelease), {
    version: 'v0.6.0',
    dmgUrl: 'https://github.com/fwoelk/momo/releases/download/v0.6.0/XRClaw-v0.6.0.dmg',
    pageUrl: 'https://github.com/fwoelk/momo/releases/tag/v0.6.0',
  });
});

test('a release without a DMG (v0.5.x) gives no DMG, but its version and release page', () => {
  const old = JSON.stringify({ html_url: 'https://github.com/fwoelk/momo/releases/tag/v0.5.2', tag_name: 'v0.5.2',
    assets: [{ name: 'XRClaw-v0.5.2.apk', browser_download_url: 'https://github.com/fwoelk/momo/releases/download/v0.5.2/XRClaw-v0.5.2.apk' }] });
  assert.deepEqual(releaseFromGithub(old),
    { version: 'v0.5.2', dmgUrl: null, pageUrl: 'https://github.com/fwoelk/momo/releases/tag/v0.5.2' });
});

test('an answer that is no release (an error, a rate limit, no answer) gives nothing', () => {
  assert.equal(releaseFromGithub(''), null);
  assert.equal(releaseFromGithub('curl: (6) Could not resolve host'), null);
  assert.equal(releaseFromGithub(JSON.stringify({ message: 'API rate limit exceeded', documentation_url: 'https://docs.github.com' })), null);
});

test('the unattended uninstaller\'s group lines become the removed, kept and failed groups (#454)', () => {
  const out = "removed: Voiceprints and logs\nkept: Speech models\nfailed: The VM, with Momo's memory\nkept: whisper-cpp, uv and caddy\n";
  assert.deepEqual(uninstallFromOutput(out),
    { removed: ['Voiceprints and logs'], kept: ['Speech models', 'whisper-cpp, uv and caddy'], failed: ["The VM, with Momo's memory"] });
  assert.deepEqual(uninstallFromOutput(''), { removed: [], kept: [], failed: [] });   // it ended before its group lines
  assert.deepEqual(uninstallFromOutput('removed /Library/x\nnoise: y\n'), { removed: [], kept: [], failed: [] });
});
