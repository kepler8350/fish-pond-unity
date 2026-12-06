@echo off
chcp 65001 >nul
cd /d "%~dp0"
set PY=py -3
where py >nul 2>nul || set PY=python
%PY% -c "import pyrealsense2, cv2, numpy" >nul 2>nul
if errorlevel 1 (
  echo 필요한 패키지가 없어서 먼저 설치합니다...
  %PY% -m pip install -r requirements_realsense.txt
)
echo RealSense 터치 인식을 시작합니다. (시작할 때 바닥 위에서 비켜 주세요)
%PY% realsense_touch.py --show %*
if errorlevel 1 pause
