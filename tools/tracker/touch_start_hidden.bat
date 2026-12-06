@echo off
chcp 65001 >nul
cd /d "%~dp0"
set PY=py -3
where py >nul 2>nul || set PY=python
rem 창 없이 터치 인식만 실행 (런처가 자동으로 켤 때 사용)
%PY% realsense_touch.py %*
