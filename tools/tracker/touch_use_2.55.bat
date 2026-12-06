@echo off
chcp 65001 >nul
cd /d "%~dp0"
set PY=py -3
where py >nul 2>nul || set PY=python
echo RealSense 라이브러리를 많이 쓰이는 2.55 버전으로 바꾼 뒤 다시 점검합니다.
echo (점검은 단계마다 최대 40초 걸릴 수 있어요. 창을 닫지 말고 기다려 주세요)
%PY% -m pip install "pyrealsense2==2.55.1.6486"
echo.
%PY% realsense_touch.py --check
echo.
echo 결과는 touch_log.txt 에 저장됐습니다.
pause
