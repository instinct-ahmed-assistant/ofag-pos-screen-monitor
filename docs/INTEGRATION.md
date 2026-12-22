# Putting the module into the POS

The folder `src/Ofag.ScreenMonitor/` is the whole feature. Copy it into the POS solution as a
project and reference it from the WPF app. It needs `net8.0-windows` and nothing else - no
NuGet package, no third-party DLL, no service.

## What the host app provides

1. **The window handle to record.** The main till window: `new WindowInteropHelper(window).Handle`.
   Recording the whole desktop instead would capture the owner's other windows, so the module
   takes one handle.
2. **The staff list.** Who exists and who may watch:

       var permissions = new WatchPermissions()
           .WithUser(new WatchUser { Id = "owner",  DisplayName = "...", Role = "owner",  CanWatch = true,  WatchKey = <generated> })
           .WithUser(new WatchUser { Id = "cashier", DisplayName = "...", Role = "cashier", CanWatch = false, WatchKey = <generated> });

   `WatchKey` is the secret the viewer presents. Generate one per person and keep it with that
   person's account; rotate it to revoke watching without touching anything else. A person who
   is not in the list is refused.
3. **The retention value the owner set**, in days, 1..365. Anything outside that range throws.

## Starting it

    var options = new ScreenMonitorOptions
    {
        RecordingsRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OFAG-POS", "recordings"),
        RetentionDays  = ownerRetentionDays,
        Port           = 47800,
        ListenOnLan    = true
    };

    var monitor = new ScreenMonitorService(options, permissions);
    monitor.Start(tillWindowHandle);
    var server = monitor.StartServer();   // http://<till-ip>:47800/?key=<the person's key>

`Start` captures on a timer, masks, stores and sweeps retention on its own schedule. Call
`monitor.Stop()` and `server.Stop()` on shutdown.

## Answering on the shop network

Windows reserves the right to listen on all interfaces. Once per till, as administrator:

    netsh http add urlacl url=http://+:47800/ user=Everyone
    netsh advfirewall firewall add rule name="OFAG screen monitor" dir=in action=allow protocol=TCP localport=47800

Without that the module still starts, but it says so: `server.StartNote` reports that it is
answering on this machine only. Nothing here needs a paid service; the phone or laptop watching
just has to be on the same network and open the till's address.

## What the module does not do

- It does not record audio, keystrokes or clipboard.
- It does not upload anything. If the owner wants to watch from outside the shop, that is a
  separate decision about exposing the till, and it is not part of this module.
- It does not decide who is an owner. The host app supplies the staff list and the owner's
  retention value; the module enforces them.
