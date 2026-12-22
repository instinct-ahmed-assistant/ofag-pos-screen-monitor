# What is proved, and how

Every claim below is produced by a run, not by reading the code. The run is
`harness/Ofag.ScreenMonitor.Proof`, it writes `proof.json` and the frames it judged, and it
exits non-zero if any check failed.

## 1. Passwords are masked because they are password fields

A real WPF window, 1024 wide - the POS's own minimum width - holding a real `PasswordBox` with
text in it. The recorder captures the window, asks UI Automation which controls report
`IsPassword = true`, paints those rectangles black, and then measures the stored frame.

Pass conditions, all of which must hold on every frame:

- at least one password region was found by the `IsPassword` property;
- every password region is **100%** black in the stored frame;
- the rest of the frame is **more than 90%** not black, so the mask did not simply blacken
  everything;
- the region held visible text **before** masking, so the mask did something.

Numbers from the run are in `proof.json` under
`password fields are masked because they are password fields`.

## 2. Retention deletes by deletion

Three real recording files are written to disk with their own timestamps: one two days old, one
twelve hours old, one just written. The window is set to one day and the sweep runs.

- the two-day-old file **no longer exists** (`File.Exists` false);
- the twelve-hour-old and the fresh file still exist;
- windows of 0 and 366 days are refused; 1 and 365 are accepted.

## 3. Who may watch is proved by refusal

Three staff accounts: owner and manager may watch, the cashier may not. Against the running
viewer on the till:

- owner and manager get **200** for the recording list and the owner gets a PNG frame;
- the cashier gets **403** for both;
- a request with no key gets **403**;
- each refusal appears in the audit file with the person and the reason.

## 4. The phone path

**Not checked.** No phone is paired to the machine that runs the proof, so nothing here says a
phone can open the viewer. The viewer is a plain web page on the till's own address, which a
phone on the same network can open, but that has not been tried and is not claimed.

## 5. Free

Recordings are PNG files in a folder on the till. The viewer is an `HttpListener` in the POS
process. There is no cloud account, no subscription, no API key and no card anywhere in the
module, and the proof run makes no outbound network request.
