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
echo 게임을 프로젝터에 띄워 두세요 (런처 조작: 버튼으로 잡기).
echo 카메라 화면에서 둥근 버튼(통) 가운데를 1 빨강(왼쪽 아래) - 2 노랑(오른쪽 아래) - 3 초록(오른쪽 위) - 4 파랑(왼쪽 위) 순서로 클릭하세요.
%PY% realsense_touch.py --calibrate-buttons %*
pause
