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
echo (원 안 어디든 터치 방식용) 게임에서 F2 로 보정 마커를 켜고, 카메라 화면에서 마커 1-2-3-4 를 클릭하세요.
%PY% realsense_touch.py --calibrate %*
pause
