# TriggerFix

TriggerFix restores full analog travel on worn gamepad triggers. It reads an XInput controller on Windows and sends the calibrated trigger values to a virtual Xbox 360 controller.

## Get started

1. Download and run `TriggerFix.exe` from [Releases](../../releases). The build targets Windows 10/11 x64 and includes the .NET runtime.
2. Connect your controller in XInput mode. If TriggerFix shows an **Install ViGEmBus** button (**Установить ViGEmBus**), click it and approve the Windows prompt. TriggerFix downloads the pinned installer from the official release, checks its SHA-256 hash and Authenticode signature, and runs it. Restart Windows if requested.
3. Choose the controller slot. Squeeze a trigger to confirm that its input bar moves.
4. Calibrate LT and RT separately with **Калибровать**. Leave the selected trigger released, then follow the prompts to press, hold and release it three times. You can also set **Начало (%)** for the resting threshold and **Упор (%)** for the full-press threshold.
5. Click **Включить коррекцию** before launching the game. Minimize TriggerFix to keep it running in the system tray.

A full-press threshold of 72% maps a raw value of 36% to about 50% output when the resting threshold is 0%. Readings at 72% or higher produce 100% output. Settings persist per trigger. Input and output bars are live, including while virtual output is off.

If a game picks up the physical controller or responds twice, use the optional **HidHide…** button. Add `TriggerFix.exe` on HidHide's **Applications** tab, then select your physical controller on **Devices** and enable device hiding. Leave the virtual controller visible. To undo hiding, clear **Enable device hiding** in the HidHide configuration client.

ViGEmBus is an archived driver. TriggerFix uses the final official setup, version 1.22.0.

## Build

Install the .NET 10 SDK and run this command from the repo root:

```powershell
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -o artifacts/win-x64
```

The executable is written to `artifacts/win-x64/TriggerFix.exe`.
