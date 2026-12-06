@echo off
chcp 65001 >nul
cd /d "%~dp0"
set PY=py -3
where py >nul 2>nul || set PY=python
echo RealSense 터치 인식에 필요한 파이썬 패키지를 설치합니다...
%PY% -m pip install --upgrade pip
%PY% -m pip install -r requirements_realsense.txt
echo.
echo 설치가 끝났습니다. 다음은 touch_calibrate.bat 로 보정하세요.
pause
