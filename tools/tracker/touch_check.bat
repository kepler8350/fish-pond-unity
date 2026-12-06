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
echo RealSense 카메라와 설치 상태를 점검합니다...
echo (단계마다 최대 40초 걸릴 수 있어요. 창을 닫지 말고 기다려 주세요)
%PY% realsense_touch.py --check
echo.
echo 결과는 touch_log.txt 에도 저장됐습니다.
pause
