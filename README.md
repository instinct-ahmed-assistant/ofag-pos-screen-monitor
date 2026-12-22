# Screen monitoring and recording for the pharmacy POS

The rebuilt screen-monitoring feature: the till's own screen recorded on the till's own disk,
password fields masked because they are password fields, retention the owner sets from 1 to
365 days, and per-person permission for who may watch - watched from anywhere over the shop's
own network, with no paid server, no plan and no card.

Nothing here is a mock: the masking is measured on stored frames, retention is proved by a
deleted file, and permission is proved by a refusal that is written down.

## Where this goes in the product

This repository exists because the product tree was not reachable from the account that holds
this work (the private POS source repos answer 404). The module is therefore kept as a folder
that can be copied in unchanged, not reimplemented:

    src/Ofag.ScreenMonitor/          <- copy this folder into the POS solution

It has no dependency on the proof harness and no package reference at all. In the POS solution
it is a project reference from the WPF app. `docs/INTEGRATION.md` lists exactly what the host
app has to provide (a window handle, a user list, an owner-set retention value) and the four
lines of code that start it.

## What is here

    src/Ofag.ScreenMonitor/          the module
      Capture/DesktopCapture.cs      GDI capture of one window (PrintWindow, BitBlt fallback)
      Masking/PasswordFieldScanner   finds password fields by UI Automation IsPassword
      Masking/FrameMasker.cs         paints them black and measures the result
      Recording/RecordingStore.cs    frames to a folder on the till's disk, plus index.jsonl
      Recording/RetentionPolicy.cs   1..365 day window, deletes and reports what it deleted
      Security/WatchPermissions.cs   per-person watch permission, unknown person refused
      Security/AuditLog.cs           every grant and every refusal, appended
      Server/MonitorServer.cs        viewer page, latest frame, recording list, all gated
    harness/Ofag.ScreenMonitor.Proof/ the proof run: a real WPF window with a real PasswordBox
    tools/LogicCheck/                 the portable half of the same checks, runs anywhere
    .github/workflows/proof.yml       builds both on Windows and keeps the evidence

## The two non-negotiables

**Passwords are stripped automatically.** A control is masked because UI Automation reports
`IsPassword = true` for that control. No list of field names exists anywhere in this code, so a
new password box added to the POS tomorrow is masked the first time it is drawn. The proof
stores the frame before and after masking and measures the pixels, so the claim is a number.

**It is free.** Recordings are PNG files in `%LOCALAPPDATA%\OFAG-POS\recordings` on the till.
The viewer is a page served by the till itself on the shop's network. There is no cloud
account, no subscription, no card, and nothing leaves the shop except what the owner chooses to
open in a browser.

## Running the proof

On any Windows machine with the .NET 8 SDK:

    dotnet build harness/Ofag.ScreenMonitor.Proof -c Release
    harness/Ofag.ScreenMonitor.Proof/bin/Release/net8.0-windows/Ofag.ScreenMonitor.Proof.exe C:\temp\proof

It writes `proof.json`, the stored frames, and exits non-zero if any check failed. The same
runs on every push in `.github/workflows/proof.yml`, which keeps the evidence as an artifact.

The portable half - masking maths, retention deletion, permissions, refusals - runs anywhere:

    dotnet run --project tools/LogicCheck -c Release

## Synthetic data only

Every string in this repository is invented: "Synthetic Customer", "Synthetic line 1", a proof
password that exists only to be masked. There is no shop name, no address, no phone number, no
real product and no real price anywhere in the tree, and no screenshot of a real till.
