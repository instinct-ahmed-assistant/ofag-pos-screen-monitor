# What is proved, and how

Every number below was read off a real run, not inferred. The run is
`harness/Ofag.ScreenMonitor.Proof` on a GitHub-hosted `windows-2022` machine, and its output is
committed at `docs/proof-run/proof.json`.

Environment of that run: `Microsoft Windows NT 10.0.20348.0`, screen `1024x768`, the proof window
`0,0 1024x680` at the POS's own minimum width (`MinWidth 1024`), DPI scale `1`, .NET `8.0.34`.

## 1. Passwords are masked because they are password fields - PASS

A real WPF window holding a real `PasswordBox` with text in it. The recorder captured the window,
asked UI Automation which controls report `IsPassword = true`, painted those rectangles black, and
measured the stored frames.

| what | value |
| --- | --- |
| frames captured and measured | 3 |
| password regions found per frame | 1 |
| region found | `[26,174 420x32] ControlType.Edit`, reason `IsPassword=true` |
| elements inspected per frame | 56 |
| black inside the password field (worst frame) | **100.0 %** |
| non-black over the whole frame (worst frame) | **95.54 %** (97.4 % before masking) |
| region held visible text before masking | yes, on all 3 frames |
| capture route | `PrintWindow(PW_RENDERFULLCONTENT)` |

No list of field names exists in the code. The mask is the control's own `IsPassword` flag.

## 2. Retention deletes by deletion - PASS

Three real recording files on disk with their own timestamps, a one-day window, then the sweep.

| what | value |
| --- | --- |
| files before the sweep | 3 |
| files after the sweep | 2 |
| deleted by the sweep | 1 |
| the older-than-window file still exists afterwards | **no** |
| 1 day accepted, 365 days accepted | yes, yes |
| 0 days rejected, 366 days rejected | yes, yes |

## 3. Who may watch is proved by refusal - PASS

Three staff accounts against the running viewer on the till.

| request | result |
| --- | --- |
| owner, recording list | **200** |
| manager, recording list | **200** |
| cashier, recording list | **403** (`refused: the owner has not given this person the watch permission`) |
| no key, recording list | **403** |
| owner, live frame | **200**, `image/png`, 5743 bytes |
| cashier, live frame | **403** |
| refusals written to the audit file | **2** (6 audit entries in total) |

## 4. The phone path - NOT CHECKED

No phone is paired to the machine that runs the proof, so nothing here says a phone can open the
viewer. The viewer is a plain web page on the till's own address, which a phone on the same
network should open, but that has not been tried and is not claimed.

## 5. Free - structurally true, and stated rather than proved

Recordings are PNG files in a folder on the till (`%LOCALAPPDATA%\OFAG-POS\recordings`). The
viewer is an `HttpListener` inside the POS process, answering on the till's own address. There is
no cloud account, no subscription, no API key and no card anywhere in the module, and the proof
run makes no outbound network request. That is a property of the code, not a measurement.

## What this does not say

- It does not say the feature has run on the owner's till, with his window, his printer or his
  network.
- It does not say a phone can watch.
- The window is the POS's minimum width, not a wide layout: the runner's desktop is `1024x768`.
