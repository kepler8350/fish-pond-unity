@echo off
chcp 65001 >nul
cd /d "%~dp0"
set PY=
rem 런처와 함께 들어 있는 파이썬(python 폴더)이 있으면 그걸 씀 (설치 필요 없음)
if exist "%~dp0python\python.exe" set PY="%~dp0python\python.exe"
if not defined PY py -3.12 -c "import sys" >nul 2>nul && set "PY=py -3.12"
if not defined PY py -3.11 -c "import sys" >nul 2>nul && set "PY=py -3.11"
if not defined PY py -3.10 -c "import sys" >nul 2>nul && set "PY=py -3.10"
if not defined PY py -3 -c "import sys" >nul 2>nul && set "PY=py -3"
if not defined PY python -c "import sys" >nul 2>nul && set "PY=python"
if not defined PY (
  echo [문제] 파이썬을 찾지 못했습니다. python.org 에서 Python 3.12 를 설치하세요.
  echo        설치 첫 화면에서 "Add python.exe to PATH" 를 꼭 체크하세요.
  pause
  exit /b 1
)
%PY% -c "import pyrealsense2, cv2, numpy" >nul 2>nul
if errorlevel 1 (
  echo 필요한 패키지가 없어서 먼저 설치합니다...
  %PY% -m pip install -r requirements_realsense.txt
)
echo (원 안 어디든 터치 방식용) 게임에서 F2 로 보정 마커를 켜고, 카메라 화면에서 마커 1-2-3-4 를 클릭하세요.
%PY% realsense_touch.py --calibrate %*
pause
