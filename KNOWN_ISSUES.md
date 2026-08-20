# Known issues

Observed during the first live Cara-Chat smoke test on 2026-08-17. This list is
intentionally limited to behavior seen in the running application.

## Reply formatting is still plain text

Cara's lightweight `**bold**` markers are visible instead of rendered. The
current WinUI message bubble uses a selectable `TextBlock`; any replacement
must preserve text selection and must never interpret job-posting content as
HTML or executable UI.

## Voice completion keeps the composer busy

The accepted text can appear before the `af_heart` clip finishes synthesizing,
but Send remains disabled until the stream returns its audio descriptor. This
was noticeable on a longer strongest-matches reply. Text must remain usable if
audio is slow or unavailable.

## Wide job-result rows require horizontal scrolling

The deterministic job cards work, but the last card is visibly clipped until
the user scrolls horizontally. A responsive list or compact table would use
smaller windows better.

## Large conversation histories are hard to navigate

The sidebar loaded many real Career Agent threads successfully, but it has no
filtering, grouping, or archive control. Finding a particular older career
conversation requires a long scroll.

## Branding assets are provisional

The shell and visible hero are Cara-specific, but `Assets/cara.ico` is still a
renamed copy of the original Aion icon. It needs an intentional Cara desktop
icon before packaging or distribution.

## “Model loaded” reflects backend health, not Ollama residency

The header can say the model is loaded when Career Agent can reach Ollama even
if `ollama ps` shows no model resident in VRAM. The API field and client label
need a more precise meaning before this status is relied upon diagnostically.
