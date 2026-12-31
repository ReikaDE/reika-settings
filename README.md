# reika-settings

Part of [Reika DE](https://github.com/ReikaDE), a Wayland desktop environment.

Reika's settings app. It keeps no settings of its own: each page changes
the files of the component that reads them, and the component applies a
change as soon as its file is saved, the same as for a change made by
hand.

| Component | File |
| --- | --- |
| The compositor | `~/.config/reika/comp/config.toml` |
| The shell | `~/.config/reika/shell/shell.toml` |
| The session | `~/.config/reika/session/session.toml` |
| The language, for the session at login | `~/.config/locale.conf` (`locale.conf(5)`) |
| Han characters in other programs | `~/.config/fontconfig/conf.d/50-reika-han.conf` |

The Sound page is the exception: the audio server keeps its own settings,
and the page changes them there. The power profile and the charge limit
are the system's, through power-profiles-daemon and UPower. The time zone
and network time are the computer's, through systemd's `timedated`; changing
them asks for an administrator's password. Reika's clocks follow a new time
zone at once; other programs may need to be started again. Saved networks
are NetworkManager's; joining one is done in the shell's network applet.
Bluetooth devices are BlueZ's; other devices can find the computer, and ask to
be paired, only while the page is open.

Only the key that changes is written. Comments, the order of keys, and keys
the app does not know stay as they were. A file with a mistake is never
changed: the page names the file and the line, and its settings stay
read-only until the mistake is fixed. **Defaults** removes the page's keys
from your files, so the built-in values apply again.

## Pages

| Page | ID | Settings |
| --- | --- | --- |
| Appearance | `appearance` | Theme, wallpaper, icon theme, cursor theme and size, reduce motion |
| Panel & taskbar | `panel` | Position, thickness, auto-hide, other screens' panels; grouping, labels, which windows the panel lists |
| Window behavior | `windows` | The window switcher: layout, minimized windows; title bar buttons of GTK, Chromium, and Electron programs; gaps; desktops and their names; tearing |
| Displays | `displays` | Arrangement, resolution, refresh rate, scale, primary display, adaptive sync, color depth; night light |
| Sound | `sound` | Output device, volume, balance; microphone, its volume, and a level meter while the page is shown |
| Input devices | `input` | Keyboard layouts and the key that switches them, key repeat; mouse and touchpad |
| Power | `power` | Power profile; when the screen turns off and the computer sleeps, plugged in and on battery; the power button; closing the lid; the battery's charge limit |
| Network | `network` | Saved networks: connect automatically, forget; what is connected, with its addresses, DNS servers, and adapter |
| Bluetooth | `bluetooth` | On and off, visible while the page is open; the devices with their batteries: connect, disconnect, forget; adding one, with its code |
| Region & language | `region` | Language and formats (installed locales only; at the next login, with Log out); 24-hour time and the calendar's first day; the forms of Han characters in text without a language |
| Users | `users` | Your picture and name (accountsservice), your password, and your fingerprints (fprintd, on a computer with a reader) |
| Date & time | `datetime` | Network time; the time zone, searched by city or country |

Keyboard layouts come from xkb's list (`evdev.xml`). Until the first change,
the page shows the system's keyboard, which the compositor uses while its
file sets no layout; the first change copies the system's keyboard model and
options into the file. A second layout gets Meta+Space to switch, unless a
switch key is already set. The compositor's layouts also apply while an
input method such as fcitx5 is running.

Panel & taskbar previews: each change is written at once, so the shell shows
it, and `shell.toml` as it was is kept in `~/.local/state/reika/settings/`.
**Apply** keeps the changes; **Reset**, **Discard** (asked when you leave the
page), closing the app, and the next start after a crash put the panel back
as it was, and leave the file's other keys as they are.

Displays are the exception to the files: the page asks the compositor
through `wlr-output-management-unstable-v1` and Reika's `reika_displays_v1`,
which the compositor offers to programs its `[privileged]` list gives the
`outputs` group (the compositor's defaults name
`/usr/lib/reika-settings/reika-settings`). **Apply** starts a 15-second trial and asks "Keep these
display settings?"; without an answer, even if the app is gone, the
compositor puts the previous layout back. A kept layout is saved by the
compositor, for this set of monitors. Settings an `[[outputs]]` rule in
`config.toml` sets are shown read-only.

## Running

```sh
reika-settings                     # the window, or the running one
reika-settings --page appearance   # opens a page, in the running app if there is one
```

There is one window per session. The app owns `org.reika.Settings` on the
session bus, and a second start asks the first to open its page:
`org.reika.Settings.Open(s page)` at `/org/reika/Settings`.

The pages' IDs: `appearance`, `panel`, `windows`, `displays`, `sound`,
`input`, `power`, `network`, `bluetooth`, `region`, `users`, `datetime`. Reika's shell opens them from its applets and
menus.

`--theme ID` and `--language TAG` override the settings for this window;
`--session-bus ADDRESS` names another bus (`none` for no bus).

## Building

Requires [`just`](https://github.com/casey/just), the .NET SDK, and the
`reika-toolkit` checkout beside this one (or `REIKA_TOOLKIT_DIR`).

```sh
just build
just test
just run Reika.Settings --page appearance
```

`just install` publishes the app with NativeAOT into
`$DESTDIR$PREFIX/lib/reika-settings` (`PREFIX` is `/usr/local` unless set;
the compositor's allow list names the `/usr/lib` path), with a link in
`bin` and the desktop entry. On Arch, `packaging/arch/PKGBUILD` builds a
package, with the toolkit, the protocols, and the Avalonia fork at the
revisions that `reika-epoch` pins.

The headless tests start `reika-comp` from the checkout beside this one
(`REIKA_COMP` names another). Set `REIKA_SHOTS` to a folder to keep their
screenshots.

See `CONTRIBUTING.md` for the rules every Reika repository follows.

## License

`GPL-3.0-or-later`, see `LICENSES/`.
