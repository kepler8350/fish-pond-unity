@echo off
chcp 65001 >nul
cd /d "%~dp0"
set PY=py -3
where py >nul 2>nul || set PY=python
echo 게임을 프로젝터에 띄우고 F2 로 보정 마커를 켠 다음, 카메라 화면에서 마커 1-2-3-4 를 클릭하세요.
%PY% realsense_touch.py --calibrate %*
pause
