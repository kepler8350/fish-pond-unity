@echo off
chcp 65001 >nul
cd /d "%~dp0"
set PY=py -3
where py >nul 2>nul || set PY=python
echo RealSense 터치 인식을 시작합니다. (시작할 때 바닥 위에서 비켜 주세요)
%PY% realsense_touch.py --show %*
if errorlevel 1 pause
