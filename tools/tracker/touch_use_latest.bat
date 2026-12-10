@echo off
chcp 65001 >nul
cd /d "%~dp0"
set PY=
py -3.12 -c "import sys" >nul 2>nul && set "PY=py -3.12"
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
echo RealSense 라이브러리를 최신 버전으로 되돌립니다.
%PY% -m pip install --upgrade pyrealsense2
pause
