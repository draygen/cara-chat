@echo off
REM Launch Cara Chat: start only missing Career Agent services, then open the app.
echo Starting Kokoro af_heart (if port 8820 is free)...
start "Cara voice" /B wsl -d Ubuntu -e bash -lc "ss -ltn 2>/dev/null | grep -q ':8820' && exit 0; cd /mnt/c/projects/career-agent && exec ./voice_service/.venv/bin/python voice_service/kokoro_service.py --port 8820 --preload >/tmp/cara_voice.log 2>&1"
echo Starting Career Agent (if port 8770 is free)...
start "Career Agent" /B wsl -d Ubuntu -e bash -lc "ss -ltn 2>/dev/null | grep -q ':8770' && exit 0; cd /mnt/c/projects/career-agent && exec ./.venv/bin/uvicorn careeragent.web.app:app --host 127.0.0.1 --port 8770 >/tmp/career_agent.log 2>&1"
echo Launching Cara Chat...
set "CARA_APP=%~dp0CaraChat.exe"
if not exist "%CARA_APP%" set "CARA_APP=%~dp0bin\x64\Debug\net8.0-windows10.0.19041.0\CaraChat.exe"
start "" "%CARA_APP%"
