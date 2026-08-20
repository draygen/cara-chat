# Cara Chat

Cara Chat is the dedicated Windows desktop client for Career Agent (CARA). It
was forked from the Aion Chat working tree so the generic Aion client can remain
unchanged.

The client is deliberately thin. Career Agent decides what is true, executes
deterministic actions, validates narration, and returns structured results.
Cara Chat displays that accepted reply, its underlying job rows, approval
requests, and optional `af_heart` audio.

## Run

```cmd
start-cara.cmd
```

The launcher checks the exact loopback ports before starting anything:

- `8820`: Kokoro with the existing `af_heart` voice
- `8770`: Career Agent

It never kills or replaces an existing listener. Build manually with:

```cmd
dotnet build CaraChat.csproj -c Debug -p:Platform=x64
bin\x64\Debug\net8.0-windows10.0.19041.0\CaraChat.exe
```

The API defaults to `http://127.0.0.1:8770`. Override it with
`CARA_API_URL`; `AION_API_URL` remains a compatibility fallback.

## Career-oriented behavior

- Career shortcuts for strongest matches, remote roles, the application
  pipeline, evidence gaps, and saved preferences.
- Structured job cards from the deterministic action results behind Cara's
  prose. “Ask Cara” addresses a job by company and title, never by a bare ID.
- Exact approval handling: the client retains `needs_confirmation` and sends
  the same action payload back when “Yes, save it” is clicked. The word “yes”
  is never reinterpreted into a new action.
- A dashboard button for the full Career Agent inspection UI.
- A separate `%LOCALAPPDATA%\CaraChat\voice.enabled` preference.
- One-clip-at-a-time WAV playback through Kokoro `af_heart`. Synthesis remains
  downstream of Career Agent's final grounded reply.

## API surface

| Endpoint | Purpose |
|---|---|
| `GET /api/health` | Verify that port 8770 is Career Agent and show model state |
| `GET /api/summary` | Show job, evidence, and application counts |
| `GET /api/threads`, `GET /api/threads/{id}` | Conversation list and replay |
| `POST /api/chat/stream` | Grounded reply, action results, approvals, and audio descriptor |
| `GET /api/voice/status` | Verify the selected voice provider and voice |
| `GET /api/voice/speech/{digest}` | Fetch a completed reply's WAV |
| `POST /api/voice/speak` | Regenerate an expired cached clip |
| `GET /api/worker` | Scheduler liveness, per-task state, activity ledger |
| `POST /api/worker/run/{task}` | Run one scheduled task now — the only manual-run path |
| `GET /api/backup/status` | Drive authorization, last verified backup, cadence, retention |
| `GET /api/backup/history` | Recent backup attempts |
| `POST /api/jobs/{id}/apply` | Record apply intent, return the employer's URL |
| `GET /api/applications` | Application pipeline with confirmation provenance |
| `GET /api/jobs/{id}/application-events` | The lifecycle ledger for one job |

The client always keeps the text response when voice is unavailable.

**Apply** in *Jobs* opens the employer's own application page and records that
it did — nothing more. It does not mark the job applied, because opening a page
is not submitting a form. The employer's acknowledgement email does that, via
the Gmail worker, and the job detail then reads "Applied — confirmed by the
employer" rather than the "Applied (your record…)" shown for one you recorded
yourself with **I applied to this**. The two are never rendered identically.

**Back Up Now** in *System & Sources* posts to `/api/worker/run/backup_drive` —
the ordinary manual task path, not a backup-specific endpoint — so the backup
gets the same cross-process locking, audit attribution and activity-ledger entry
as every other scheduled task. There is deliberately no restore control in the
client: staging a restore is `careeragent backup restore`, and replacing live
data is `careeragent backup promote … --yes-replace-live-data`, both terminal
operations a person performs deliberately.

Issues recorded from real use are tracked in [KNOWN_ISSUES.md](KNOWN_ISSUES.md).
