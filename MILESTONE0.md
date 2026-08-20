# Milestone 0 — the application shell

Cara is now an application shell with navigation, a workspace region and Cara
docked beside it, rather than a single-purpose chat window. Chat and voice are
unchanged: the conversation moved out of `MainWindow` into `Views/CaraPanel`
without altering its behaviour, and selecting **Chat** gives that same panel the
whole window rather than showing a second copy of it.

## What is here

| Piece | Where |
|---|---|
| Shell: navigation, workspace host, status strip, Cara dock | `MainWindow.xaml(.cs)` |
| The conversation, voice, approvals, job results | `Views/CaraPanel.xaml(.cs)` |
| Navigation state, the selected object, dock sizing | `Shell/ShellViewModel.cs` |
| The selected object, and the rules that keep it safe | `Shell/FocusContext.cs` |
| Workspace list | `Shell/Workspaces.cs` |
| MVVM primitives (no NuGet dependency) | `Mvvm/` |

Ten workspaces are listed in the rail and disabled. They arrive in later
milestones; showing the shape of the application is more use than hiding it.

## Decisions worth knowing

**Chat is not a second panel.** Selecting Chat collapses the workspace column and
gives Cara the window. Re-parenting a live conversation would mean two scroll
positions, two audio players and two sets of automation ids for one thing.

**Workspace instances are cached, not re-created.** Switching away and back keeps
scroll position, filters and selection.

**No new NuGet packages.** The MVVM primitives are ~150 lines, and WinUI 3's
missing `GridSplitter` is a `Thumb` with a drag handler. Both would otherwise
have meant a package, a restore and a changed publish for no capability gain.

**One thing, one automation identity.** Messages, job cards and buttons each
expose their text on exactly one element. This started as a UI-automation
problem and turned out to be an accessibility bug: a screen reader announced
every reply three times, and no element identified a message.

## Selected-object context

`ShellViewModel.Focus` holds what the user is looking at. Selecting a job card
sets it, the chip above the composer shows it, and the next message carries it:

```json
{"message": "why isn't this scored higher?", "focus": {"kind": "job", "id": "612"}}
```

Only the kind and the id are sent. The label is for the chip and never leaves the
client — Career Agent re-reads the row itself. See `careeragent/agent/focus.py`
for what the backend does with it, and what it refuses to do.

## Tests

```cmd
dotnet run --project tests\CaraChat.RegressionTests\CaraChat.RegressionTests.csproj -c Release
powershell -ExecutionPolicy Bypass -File tests\run-ui-automation.ps1
```

The UI run drives the app through semantic UI Automation (`winapp`) against a
disposable Career Agent sandbox on port 18770 with its own SQLite database. It
never touches the production ports and never injects mouse or keyboard input.
