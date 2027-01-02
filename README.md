<p align="center">
  <img src="docs/icon.png" alt="" width="96">
</p>

<h1 align="center">FullLock</h1>

<p align="center">
  <strong>Your phone is the steering wheel.</strong><br>
  Tilt an Android phone or a DualShock 4 to steer F1 games on your PC,<br>
  with a live dashboard in your hands and a race engineer you can talk to.
</p>

<p align="center">
  <a href="https://github.com/VictorBashayi/fulllock/releases/latest"><img src="https://img.shields.io/badge/Download_for-Windows-e0312d?style=for-the-badge" alt="Download for Windows"></a>
  <a href="https://github.com/VictorBashayi/fulllock/releases/latest"><img src="https://img.shields.io/badge/Download_for-Android-e0312d?style=for-the-badge" alt="Download for Android"></a>
</p>

<p align="center">
  <a href="https://github.com/VictorBashayi/fulllock/releases/latest"><img src="https://img.shields.io/github/v/release/VictorBashayi/fulllock?style=flat&label=version&color=3a3a40" alt="Latest version"></a>
  <a href="LICENSE"><img src="https://img.shields.io/github/license/VictorBashayi/fulllock?style=flat&color=3a3a40" alt="MIT license"></a>
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011-3a3a40?style=flat" alt="Windows 10 and 11">
  <img src="https://img.shields.io/badge/Android-8.0%2B-3a3a40?style=flat" alt="Android 8.0 or newer">
</p>

<p align="center">
  <a href="#set-up">Set up</a> ·
  <a href="#drive">Drive</a> ·
  <a href="#talk-to-your-engineer">Race engineer</a> ·
  <a href="#troubleshooting">Troubleshooting</a> ·
  <a href="docs/DEVELOPMENT.md">Build it yourself</a>
</p>

<p align="center">
  <a href="https://cdn.jsdelivr.net/gh/VictorBashayi/fulllock@main/docs/demo.mp4"><img src="docs/demo.webp" alt="FullLock in a race: the phone tilts and the car turns, the engineer answers a question over the radio, and the ERS button fires" width="860"></a><br>
  <a href="https://cdn.jsdelivr.net/gh/VictorBashayi/fulllock@main/docs/demo.mp4"><strong>Watch the demo with sound</strong></a> (42 seconds)
</p>

## What you get

- **Steering by tilt.** Hold the phone like a wheel. Its motion sensors become smooth analog steering, sent to the PC 250 times a second.
- **Every control on the phone.** Throttle, brake, gears, DRS, ERS and the gamepad buttons. Move and resize any of them to fit your hands.
- **A live dashboard.** Position, lap, gaps, sector times and battery from the game, next to your thumbs.
- **A race engineer.** Calls out what matters by voice and vibration, and answers when you ask. The speech recognition runs on your phone, offline.
- **Your laps, kept.** Every race lap by lap with sectors, plus your ten fastest Time Trial laps on each track.
- **DualShock 4 too.** Bank a PS4 pad to steer, by USB or Bluetooth, with its triggers as pedals and rumble from the game.

The game sees an ordinary Xbox 360 controller, so there is nothing to mod.

<p align="center">
  <img src="docs/hero.png" alt="FullLock on the PC, with the phone app in front of it: pedals, gears, DRS, ERS and a live steering wheel" width="860">
</p>

<table>
  <tr>
    <td width="50%"><img src="docs/phone-race.png" alt="The phone during a race: full throttle, 310 km/h, and the engineer saying DRS enabled"></td>
    <td width="50%"><img src="docs/phone-laps.png" alt="The phone's lap times page: the fastest laps at Sakhir with gaps and sectors"></td>
  </tr>
  <tr>
    <td align="center">In a race, with a call from the engineer</td>
    <td align="center">Your fastest laps on each track</td>
  </tr>
</table>

## Set up

You need a **Windows 10 or 11** PC (64-bit), an F1 game that accepts an Xbox controller, and either an **Android 8.0+ phone** on the same Wi-Fi or a **DualShock 4** (PS4 pad), by USB or Bluetooth.

The dashboard, the engineer and the saved laps read the game's telemetry, and are made for and tested with **F1 2021**.

### 1. Install on the PC

Download `FullLock-Setup-<version>.exe` from the [latest release](https://github.com/VictorBashayi/fulllock/releases/latest) and run it.

- FullLock isn't code-signed yet, so Windows SmartScreen may warn you. Click **More info → Run anyway**. You can check the file against `SHA256SUMS.txt` on the release page.
- Setup also installs **ViGEmBus**, the driver behind the virtual Xbox controller.
- Using a DualShock 4? Tick **Install HidHide** as well.

### 2. Install on the phone

On the phone, download `FullLock-<version>.apk` from the [same page](https://github.com/VictorBashayi/fulllock/releases/latest) and open it. Allow your browser to install apps when Android asks.

### 3. Set up the game

- **Controller calibration:** steering deadzone **0**, steering linearity **0**, and steering saturation to taste. FullLock applies its own.
- **Telemetry settings:** turn **UDP Telemetry** on, leave the port at **20777**, and set the IP to `127.0.0.1`. If FullLock runs on a different PC from the game, use that PC's IP.

## Drive

### With a phone

1. Open **FullLock** on the PC, then on the phone. They find each other on the Wi-Fi.
2. First time only: tap **Scan QR** on the phone and point it at the code on the PC, or type the code in.
3. Hold the phone straight, like a wheel, and tap **Set centre** in Settings → Steering.
4. Start the game and drive.

### With a DualShock 4

1. Close DS4Windows, Steam Input and any other pad mapper.
2. Plug the pad in by USB, or pair it in Windows Bluetooth settings (hold **SHARE** and **PS** until its light flashes). Then open **FullLock**.
3. Hold the pad **flat and still for a second** while the window says **Hold still**. Then bank it left or right to steer.

<details>
<summary>Tune the DualShock 4 steering</summary>
<br>

Use − and + on the home page, scroll over the value, or press the keys. Your settings are saved.

| Setting | What it does | Keys |
|---|---|---|
| Lock | How far you bank for full lock | `[` `]` |
| Deadzone | How much tilt around the centre is ignored | `-` `=` |
| Curve | How the steering builds up as you bank | `,` `.` |

</details>

Closing the window leaves FullLock running by the clock, so you keep steering. Click its icon there for a small panel, or to quit. You can change this under **Settings**.

## Talk to your engineer

Turn on **Radio button** in the phone's Settings → Engineer. Then tap **RADIO** and ask, in English:

| Ask about | For example |
|---|---|
| **The cars around you** | "What tyres is the guy ahead on" · "Battery of the car behind" |
| **Strategy** | "Am I pitting this lap" · "Has the car ahead pitted" |
| **Your car** | "How hot is my rear right tyre" · "Do I have enough fuel to finish" |
| **Your pace** | "Where am I losing time" · "How many laps left" |

What you asked is saved with the race, under the lap you asked it on.

<p align="center">
  <img src="docs/race.png" alt="A race at Bahrain in FullLock: every lap with its sectors, and the engineer's answers under the lap they were asked on" width="760">
</p>

Prefer less chatter? Set how much the engineer talks: **Off**, **Quiet**, **Balanced** or **Talkative**.

## Troubleshooting

<details>
<summary><strong>The phone can't find the PC</strong></summary>
<br>

- Make sure both are on the same Wi-Fi. A hotspot from the phone works too.
- Set that network to **Private** in Windows (Settings → Network & internet → your network). Setup only lets FullLock through the firewall on Private networks, so it never listens on public Wi-Fi. Windows often marks a new network or a hotspot as Public.
- Some routers stop devices from talking to each other ("AP isolation" or "guest network"). Use the main network.
- A PC with both Ethernet and Wi-Fi on the same network may take a couple of seconds to connect. If it never does, turn one of them off.

</details>

<details>
<summary><strong>"Code doesn't match this PC"</strong></summary>
<br>

Check the code on the PC: click **Pair phone** at the top of the window. The phone also shows this message when the PC didn't answer at all, so go through "The phone can't find the PC" as well. **Forget** and **Re-pair** are in the phone's Settings → Connection.

</details>

<details>
<summary><strong>The game sees two controllers, or the steering fights itself (DualShock 4)</strong></summary>
<br>

The game is reading the real pad as well as the virtual one. Run setup again and tick **Install HidHide**, or get it from [HidHide releases](https://github.com/nefarius/HidHide/releases/latest). FullLock then hides the real pad from games while it runs, and brings it back when you quit.

</details>

<details>
<summary><strong>The steering jumps around or doesn't respond (DualShock 4)</strong></summary>
<br>

Another pad tool, such as DS4Windows, Steam Input or JoyShockMapper, is using the pad too. Close it and restart FullLock.

</details>

<details>
<summary><strong>"ViGEmBus isn't installed"</strong></summary>
<br>

Click **Get ViGEmBus** in the window, run setup again, or install [ViGEmBus](https://github.com/nefarius/ViGEmBus/releases/latest) yourself. Then restart the PC.

</details>

<details>
<summary><strong>Updating from the old "F1 Controller" phone app</strong></summary>
<br>

Uninstall it first. FullLock has a different app id and won't replace it.

</details>

<details>
<summary><strong>Pairing another phone, or changing the code</strong></summary>
<br>

Click **Pair phone** on the PC to show the code again. Any number of phones can be paired, but only one drives at a time. When typing the code, case and dashes don't matter.

For a new code, close FullLock, run this in a Command Prompt, and open FullLock again:

```
"C:\Program Files\FullLock\FullLock.exe" --new-code
```

Every phone then has to pair again.

</details>

<details>
<summary><strong>Portable version and custom ports</strong></summary>
<br>

The release page also has a portable zip. It needs [ViGEmBus](https://github.com/nefarius/ViGEmBus/releases/latest) installed separately, and your own firewall rule for the phone.

Setup's firewall rule covers UDP 5555 and 20777 from your local network. If you start FullLock with another `--port`, add a rule for it.

</details>

Something else? [Open an issue](https://github.com/VictorBashayi/fulllock/issues).

## Privacy

FullLock doesn't collect anything, and nothing goes to the internet. The phone and the PC talk directly over your own network.

Pairing stops anyone else on your Wi-Fi from driving your PC's controller or pretending to be your PC. The traffic isn't encrypted, though, so someone on the same Wi-Fi could read your inputs and race data.

Settings and laps are in `%APPDATA%\FullLock`, and logs in `%LOCALAPPDATA%\FullLock\logs`. The uninstaller offers to delete both.

## Build it yourself

The PC app is C# and WPF on .NET 8, and the phone app is Kotlin with Jetpack Compose. The [developer guide](docs/DEVELOPMENT.md) covers building, the packet format and how the steering works.

## License

[MIT](LICENSE). Third-party parts are listed in [installer/THIRD-PARTY-NOTICES.txt](installer/THIRD-PARTY-NOTICES.txt) for the PC and [THIRD-PARTY-NOTICES.txt](android/app/src/main/assets/THIRD-PARTY-NOTICES.txt) for the phone.

FullLock is an independent hobby project. It is not affiliated with Formula One, Formula One Licensing B.V., Codemasters or EA.
