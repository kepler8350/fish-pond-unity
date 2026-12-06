@echo off
chcp 65001 >nul
cd /d "%~dp0"
set PY=py -3
where py >nul 2>nul || set PY=python
echo RealSense 라이브러리를 최신 버전으로 되돌립니다.
%PY% -m pip install --upgrade pyrealsense2
pause
