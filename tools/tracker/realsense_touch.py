#!/usr/bin/env python3
"""
Intel RealSense 깊이 카메라로 바닥 터치 인식 → Unity 바다 놀이 게임으로 UDP 전송

천장(또는 높은 곳)에 단 RealSense(D415/D435/D455 등)가 바닥을 내려다보며
「빈 바닥」 깊이를 기억해 두고, 바닥에서 조금(기본 1~12cm) 떠 있는 것만 터치로 봅니다.
→ 바닥에 닿은 손·발은 터치, 서 있는 몸·지나가는 팔은 터치가 아님.

설치 (한 번):  setup_realsense.bat  (또는  py -3 -m pip install -r requirements_realsense.txt)

1) 보정 (설치 후 한 번):  touch_calibrate.bat  (python realsense_touch.py --calibrate)
   - 게임(아무 게임이나)을 프로젝터에 띄우고 F2 → 둥근 화면 안에 보정 마커 1~4가 나옴
   - 카메라 화면에서 마커 1 → 2 → 3 → 4 를 차례로 마우스로 클릭 (오른쪽 클릭 = 되돌리기)
     · 마우스 대신 마커 위를 손으로 누르고 스페이스를 눌러도 됨
   - 4개를 찍으면 touch_calib.json 저장
2) 실행:  touch_start.bat  (python realsense_touch.py --show)
   - 시작할 때 바닥에 아무것도 없어야 함 (빈 바닥을 2초간 기억). 나중에 b 키로 다시 기억
   - 창의 막대로 「터치 높이」「최소 크기」를 조절, s 키로 저장, q 종료

방식 (--mode)
  buttons (기본): 4명 앞 둥근 버튼(통) 자리만 봄. 자리 안을 밟거나 누르면 그 버튼 가운데 좌표를 보냄 (번호 1~4 = P1~P4)
  free          : 원 안 어디든 최대 8곳

잡음: 빈 바닥을 기억할 때 점마다 깊이 흔들림을 재서, 그보다 충분히 높이 떠 있어야 터치로 봄 (막대 noise x10)

보내는 메시지: "3 0.5230 0.3310\n" (터치 번호 1~8, 화면 가로, 세로 / 원점 왼쪽 위)
              "3 -1 -1"  → 3번 터치가 떨어짐
"""
import argparse
import json
import math
import os
import socket
import sys
import time

HERE = os.path.dirname(os.path.abspath(__file__))

try:
    import cv2
    import numpy as np
except ImportError as _e:
    _msg = "[문제] OpenCV/NumPy 가 없습니다 → setup_realsense.bat 를 실행하세요. (%s, 파이썬 %s)" % (_e, sys.version.split()[0])
    print(_msg)
    with open(os.path.join(HERE, "touch_log.txt"), "w", encoding="utf-8") as _f:
        _f.write(_msg + "\n")
    sys.exit(1)
COLORS = [(90, 107, 255), (63, 210, 255), (151, 220, 61), (255, 169, 90),
          (255, 120, 220), (120, 255, 255), (200, 200, 255), (160, 255, 160)]


def marker_viewports(aspect):
    """Unity PondGame.MarkerViewports() 와 같은 식 (ir_tracker.py 와 같음).
    둥근 화면 안 대각선 4곳 (왼쪽 위 → 오른쪽 위 → 오른쪽 아래 → 왼쪽 아래), 원점 왼쪽 위."""
    m = min(aspect, 1.0)
    r = 0.735 * m
    out = []
    for deg in (135, 45, 315, 225):
        a = math.radians(deg)
        out.append((0.5 + r * math.cos(a) / (2 * aspect), 0.5 - r * math.sin(a) / 2))
    return out


def circle_viewports(aspect, scale=1.02, n=72):
    """둥근 게임 화면 테두리 (반지름 = 화면 짧은 변 × 0.98 / 2) 를 뷰포트 좌표로"""
    m = min(aspect, 1.0)
    r = 0.98 * m * scale
    return [(0.5 + r * math.cos(t) / (2 * aspect), 0.5 - r * math.sin(t) / 2)
            for t in np.linspace(0, 2 * math.pi, n, endpoint=False)]


PLAYER_DEG = (225, 315, 45, 135)   # Unity PondGame.PlayerDeg (P1 왼쪽 아래, P2 오른쪽 아래, P3 오른쪽 위, P4 왼쪽 위)


def zone_viewports(aspect, i, center=0.82, radius=0.16, n=36):
    """플레이어 i 앞 둥근 버튼(통) 자리를 뷰포트 좌표로: (가운데, 테두리 점들).
    버튼은 원 반지름의 0.84 자리(반지름 0.1, 누르는 범위 1.45배), 통은 0.8 자리(반지름 0.14)라서
    둘 다 덮도록 0.82 자리, 반지름 0.16 으로 잡음."""
    m = min(aspect, 1.0)
    rc, rz = 0.98 * m * center, 0.98 * m * radius
    a = math.radians(PLAYER_DEG[i])
    cx, cy = rc * math.cos(a), rc * math.sin(a)
    to_vp = lambda x, y: (0.5 + x / (2 * aspect), 0.5 - y / 2)  # noqa: E731
    ring = [to_vp(cx + rz * math.cos(t), cy + rz * math.sin(t)) for t in np.linspace(0, 2 * math.pi, n, endpoint=False)]
    return to_vp(cx, cy), ring


# ---------------------------------------------------------------------------- 설정 저장
DEFAULTS = {"min_h": 15, "max_h": 300, "min_area": 120, "zone_area": 40, "noise_k": 4.0, "smooth": 0.55, "zone_scale": 1.0}


def load_settings(path):
    s = dict(DEFAULTS)
    if os.path.exists(path):
        try:
            with open(path, encoding="utf-8") as f:
                s.update(json.load(f))
        except Exception as e:  # noqa: BLE001
            print("[경고] 설정 파일을 읽지 못했습니다:", e)
    return s


def save_settings(path, s):
    with open(path, "w", encoding="utf-8") as f:
        json.dump(s, f, indent=2)
    print("설정 저장 →", path)


def load_calib(path):
    if not os.path.exists(path):
        print("[경고] %s 가 없습니다. touch_calibrate.bat 로 보정하기 전까지는 카메라 화면 비율 그대로 보냅니다." % path)
        return None, None
    with open(path, encoding="utf-8") as f:
        c = json.load(f)
    return np.array(c["H"], dtype=np.float64), c.get("aspect")


# ---------------------------------------------------------------------------- 터치 찾기 (카메라와 무관, 테스트 가능)
class TouchDetector:
    """빈 바닥 깊이(mm)를 기억하고, 바닥에서 min_h~max_h mm 떠 있는 덩어리를 터치로 찾음."""

    def __init__(self, shape):
        self.shape = shape
        self.bg = None
        self.noise = None
        self.roi = np.ones(shape, np.uint8)
        self._stack = []

    # 빈 바닥 기억 ---------------------------------------------------------------
    def begin_background(self):
        self._stack = []
        self.bg = None

    def add_background(self, depth_mm):
        self._stack.append(depth_mm.astype(np.float32))

    def finish_background(self):
        st = np.stack(self._stack)
        st[st <= 0] = np.nan
        with np.errstate(all="ignore"):
            bg = np.nanmedian(st, axis=0)
        bg = np.nan_to_num(bg, nan=0.0).astype(np.float32)
        # 작은 구멍(깊이 없음)은 주변 바닥 값으로 메움
        k = np.ones((5, 5), np.uint8)
        for _ in range(4):
            holes = bg <= 0
            if not holes.any():
                break
            bg = np.where(holes, cv2.dilate(bg, k), bg)
        # 점마다 깊이 흔들림(잡음) 크기: 멀리 있는 바닥일수록 큼 → 그만큼 높아야 터치로 봄
        with np.errstate(all="ignore"):
            noise = 1.4826 * np.nanmedian(np.abs(st - bg[None]), axis=0)
            valid_frac = np.mean(np.isfinite(st), axis=0)
        noise = np.nan_to_num(noise, nan=1e6).astype(np.float32)
        noise[valid_frac < 0.7] = 1e6   # 깊이가 자주 끊기는 점은 믿지 않음
        self.noise = noise
        self.bg = bg
        self._stack = []

    @property
    def collecting(self):
        return self.bg is None

    def set_roi_polygon(self, pts):
        self.roi = np.zeros(self.shape, np.uint8)
        cv2.fillPoly(self.roi, [np.round(np.array(pts)).astype(np.int32)], 1)

    # 한 프레임 ---------------------------------------------------------------------
    def mask(self, depth_mm, min_h, max_h, noise_k=0.0, open_px=5):
        """바닥에서 min_h~max_h mm 떠 있는 점 (잡음 크기 × noise_k 보다도 높아야 함). (마스크 0/255, 높이 지도)"""
        d = depth_mm.astype(np.float32)
        valid = (d > 0) & (self.bg > 0)
        h = np.where(valid, self.bg - d, 0).astype(np.float32)
        # 5x5 이웃 평균으로 잡음을 줄임 (깊이 없는 점은 빼고 평균)
        vf = valid.astype(np.float32)
        cnt = cv2.blur(vf, (5, 5))
        h = np.where(cnt > 0.3, cv2.blur(h, (5, 5)) / np.maximum(cnt, 1e-3), 0)
        valid = valid & (cnt > 0.3)
        # 평균 낸 높이의 잡음은 점 하나 잡음의 약 1/2.5
        lo = min_h if self.noise is None or noise_k <= 0 else np.maximum(min_h, self.noise / 2.5 * noise_k)
        touch = valid & (h >= lo) & (h <= max_h) & (self.roi > 0)
        m = touch.astype(np.uint8) * 255
        if open_px > 1:
            m = cv2.morphologyEx(m, cv2.MORPH_OPEN, np.ones((open_px, open_px), np.uint8))
        return m, np.where(valid, h, 0)

    def detect(self, depth_mm, min_h, max_h, min_area, max_points=8, noise_k=0.0):
        """반환: (터치 목록 [(x, y, 넓이)], 높이 지도 mm)"""
        m, hmap = self.mask(depth_mm, min_h, max_h, noise_k)
        valid = hmap != 0
        h = hmap
        m = cv2.morphologyEx(m, cv2.MORPH_CLOSE, np.ones((7, 7), np.uint8))
        n, _, stats, cents = cv2.connectedComponentsWithStats(m)
        blobs = []
        for i in range(1, n):
            a = int(stats[i, cv2.CC_STAT_AREA])
            if a >= min_area:
                blobs.append((float(cents[i][0]), float(cents[i][1]), a))
        blobs.sort(key=lambda b: -b[2])
        return blobs[:max_points], np.where(valid, h, 0)


class Zones:
    """4개 둥근 버튼 자리만 봄. 자리 안에 바닥에서 떠 있는 점이 zone_area 개 이상이면 「누름」.
    켜질 때 2프레임, 꺼질 때 3프레임 연속이어야 바뀜 (깜빡임 방지)."""

    def __init__(self, shape, H, aspect, btn=None, scale=1.0):
        """btn: touch_buttons.json 내용 (버튼 가운데를 카메라 화면에서 직접 찍은 것). 있으면 그걸 씀."""
        self.masks, self.centers_vp, self.polys, self.area = [], [], [], []
        Hinv = np.linalg.inv(H) if H is not None else None
        h, w = shape
        for i in range(4):
            c, ring = zone_viewports(aspect, i)
            if btn is not None:
                cx, cy = btn["centers"][i]
                r = btn["radius"] * scale
                poly = np.array([(cx + r * math.cos(t), cy + r * math.sin(t)) for t in np.linspace(0, 2 * math.pi, 36, endpoint=False)])
            elif Hinv is not None:
                poly = cv2.perspectiveTransform(np.array([ring], dtype=np.float64), Hinv)[0]
            else:
                poly = np.array([(x * w, y * h) for x, y in ring])
            m = np.zeros(shape, np.uint8)
            cv2.fillPoly(m, [np.round(poly).astype(np.int32)], 1)
            self.masks.append(m > 0)
            self.polys.append(np.round(poly).astype(np.int32))
            self.centers_vp.append(c)
            self.area.append(int(m.sum()))
        self.on = [False] * 4
        self.streak = [0] * 4
        self.counts = [0] * 4

    def update(self, touch_mask, zone_area):
        """반환: (새로 눌린 번호들, 떨어진 번호들)"""
        pressed, released = [], []
        t = touch_mask > 0
        for i in range(4):
            n = int(np.count_nonzero(t & self.masks[i]))
            self.counts[i] = n
            want = n >= zone_area if not self.on[i] else n >= zone_area * 0.5
            if want != self.on[i]:
                self.streak[i] += 1
                if self.streak[i] >= (2 if want else 3):
                    self.on[i] = want
                    self.streak[i] = 0
                    (pressed if want else released).append(i)
            else:
                self.streak[i] = 0
        return pressed, released


class Tracker:
    """프레임 사이 같은 터치에 같은 번호(1~max)를 붙임. 잠깐 끊겨도(0.12초) 이어 줌."""

    def __init__(self, max_points=8, match_px=70, keep_sec=0.12):
        self.max = max_points
        self.match2 = match_px * match_px
        self.keep = keep_sec
        self.tracks = {}  # id -> dict(x, y, last)

    def update(self, blobs, now):
        free = list(range(len(blobs)))
        for tid, t in sorted(self.tracks.items(), key=lambda kv: -kv[1]["last"]):
            best, bd = None, self.match2
            for bi in free:
                dx, dy = blobs[bi][0] - t["x"], blobs[bi][1] - t["y"]
                if dx * dx + dy * dy < bd:
                    best, bd = bi, dx * dx + dy * dy
            if best is not None:
                t["x"], t["y"], t["last"] = blobs[best][0], blobs[best][1], now
                free.remove(best)
        for bi in free:
            ids = [i for i in range(1, self.max + 1) if i not in self.tracks]
            if not ids:
                break
            self.tracks[ids[0]] = {"x": blobs[bi][0], "y": blobs[bi][1], "last": now, "new": True}
        gone = [tid for tid, t in self.tracks.items() if now - t["last"] > self.keep]
        for tid in gone:
            del self.tracks[tid]
        return gone


def parent_alive(pid):
    """게임 런처(부모)가 아직 켜져 있나 (Windows). 런처가 꺼지면 같이 끝나려고 씀."""
    if not pid:
        return True
    if os.name != "nt":
        try:
            os.kill(pid, 0)
            return True
        except OSError:
            return False
    import ctypes
    k32 = ctypes.windll.kernel32
    h = k32.OpenProcess(0x1000, False, pid)  # PROCESS_QUERY_LIMITED_INFORMATION
    if not h:
        return False
    code = ctypes.c_ulong()
    ok = k32.GetExitCodeProcess(h, ctypes.byref(code))
    k32.CloseHandle(h)
    return bool(ok) and code.value == 259  # STILL_ACTIVE


def to_viewport(H, size, x, y):
    if H is None:
        w, h = size
        return x / w, y / h
    p = cv2.perspectiveTransform(np.array([[[x, y]]], dtype=np.float64), H)[0][0]
    return float(p[0]), float(p[1])


# ---------------------------------------------------------------------------- 카메라
class Camera:
    def __init__(self, width, height, fps, color=False):
        try:
            import pyrealsense2 as rs
        except ImportError:
            sys.exit("pyrealsense2 가 없습니다. setup_realsense.bat 를 먼저 실행하세요.")
        self.rs = rs
        ctx = rs.context()
        for _ in range(8):   # 방금 다른 프로그램이 놓은 카메라가 다시 보일 때까지 잠깐 기다림
            if len(ctx.query_devices()) > 0:
                break
            time.sleep(1.0)
        if len(ctx.query_devices()) == 0:
            sys.exit("RealSense 카메라를 찾지 못했습니다. USB 3 포트에 꽂혀 있는지 확인하세요.")
        dev = ctx.query_devices()[0]
        print("카메라:", dev.get_info(rs.camera_info.name), dev.get_info(rs.camera_info.serial_number))
        usb = dev.get_info(rs.camera_info.usb_type_descriptor) if dev.supports(rs.camera_info.usb_type_descriptor) else "?"
        print("USB:", usb)
        if usb.startswith("2"):
            print("[알림] 카메라가 USB 2 로 연결돼 있어요. 컬러 영상이 안 나오거나 느릴 수 있어요 → USB 3 포트(파란색)에 직접 꽂으세요.")
        self.pipe = rs.pipeline()
        self.align = None
        self.has_color = False
        prof = None
        if color:
            # 보정용: 기본은 컬러(RGB) 카메라. 프로젝터가 비춘 버튼은 컬러에서만 잘 보임 (적외선에는 거의 안 보임)
            # 컬러 영상은 깊이 영상 자리에 맞춰(align) 씀. 여러 설정을 차례로 시도
            tries = [((width, height, fps), (640, 480, fps)), ((640, 480, 30), (640, 480, 30)),
                     ((640, 480, 15), (640, 480, 15)), ((480, 270, 15), (424, 240, 15))]
            for (dw, dh, df), (cw, ch, cf) in tries:
                cfg = rs.config()
                cfg.enable_stream(rs.stream.depth, dw, dh, rs.format.z16, df)
                cfg.enable_stream(rs.stream.color, cw, ch, rs.format.bgr8, cf)
                try:
                    prof = self.pipe.start(cfg)
                    self.align = rs.align(rs.stream.depth)
                    self.has_color = True
                    print("컬러(RGB) 카메라로 보정합니다: 깊이 %dx%d, 컬러 %dx%d @%d" % (dw, dh, cw, ch, cf))
                    break
                except RuntimeError as e:
                    print("  컬러 설정 %dx%d@%d 실패: %s" % (cw, ch, cf, e))
                    prof = None
            if prof is None:
                print("[알림] 컬러(RGB) 카메라를 열 수 없어 적외선 화면으로 보정합니다 (버튼이 잘 안 보일 수 있어요). USB 3 연결을 확인하세요.")
        cfg = rs.config()
        cfg.enable_stream(rs.stream.depth, width, height, rs.format.z16, fps)
        cfg.enable_stream(rs.stream.infrared, 1, width, height, rs.format.y8, fps)
        if prof is None:
            try:
                prof = self.pipe.start(cfg)
            except RuntimeError:
                print("[알림] %dx%d@%d 를 지원하지 않아 기본 해상도로 엽니다." % (width, height, fps))
                cfg = rs.config()
                cfg.enable_stream(rs.stream.depth)
                cfg.enable_stream(rs.stream.infrared, 1)
                prof = self.pipe.start(cfg)
        self.sensor = prof.get_device().first_depth_sensor()
        self.scale_mm = self.sensor.get_depth_scale() * 1000.0
        if self.sensor.supports(rs.option.visual_preset):
            try:
                self.sensor.set_option(rs.option.visual_preset, 3)  # High Accuracy
            except Exception:  # noqa: BLE001
                pass
        self.spatial = rs.spatial_filter()
        self.temporal = rs.temporal_filter()

    def emitter(self, on):
        if self.sensor.supports(self.rs.option.emitter_enabled):
            self.sensor.set_option(self.rs.option.emitter_enabled, 1 if on else 0)

    def auto_exposure(self):
        """적외선 화면을 밝게 (보정 화면용)"""
        try:
            if self.sensor.supports(self.rs.option.enable_auto_exposure):
                self.sensor.set_option(self.rs.option.enable_auto_exposure, 1)
        except Exception:  # noqa: BLE001
            pass

    def read_color(self):
        """(깊이 mm, 적외선, 깊이 화면 자리에 맞춘 컬러 BGR 또는 None)"""
        fs = self.pipe.wait_for_frames(2000)
        color = None
        if self.align is not None:
            fs = self.align.process(fs)
            c = fs.get_color_frame()
            if c:
                color = np.asanyarray(c.get_data()).copy()
        d = fs.get_depth_frame()
        ir = None if self.has_color else fs.get_infrared_frame(1)
        if not d or (not self.has_color and not ir):
            return None, None, None
        d = self.temporal.process(self.spatial.process(d))
        depth = np.asanyarray(d.get_data()).astype(np.float32) * self.scale_mm
        if self.has_color:
            if color is None:
                return None, None, None
            ir_img = cv2.cvtColor(color, cv2.COLOR_BGR2GRAY)   # 적외선 대신 컬러를 흑백으로
            return depth, ir_img, color
        return depth, np.asanyarray(ir.get_data()), color

    def read(self):
        """(깊이 mm float32, 적외선 영상 uint8)"""
        fs = self.pipe.wait_for_frames(2000)
        d = fs.get_depth_frame()
        ir = fs.get_infrared_frame(1)
        if not d or not ir:
            return None, None
        d = self.temporal.process(self.spatial.process(d))
        depth = np.asanyarray(d.get_data()).astype(np.float32) * self.scale_mm
        return depth, np.asanyarray(ir.get_data())

    def close(self):
        try:
            self.pipe.stop()
        except Exception:  # noqa: BLE001
            pass


# ---------------------------------------------------------------------------- 보정
BTN = ["P1 RED (bottom-left)", "P2 YELLOW (bottom-right)", "P3 GREEN (top-right)", "P4 BLUE (top-left)"]
BTN_KO = ["1 빨강(왼쪽 아래)", "2 노랑(오른쪽 아래)", "3 초록(오른쪽 위)", "4 파랑(왼쪽 위)"]


def load_buttons(path):
    if not os.path.exists(path):
        return None
    with open(path, encoding="utf-8") as f:
        return json.load(f)


def save_buttons(args, pts, shape):
    d = [math.dist(pts[i], pts[(i + 1) % 4]) for i in range(4)]
    radius = 0.12 * sum(d) / 4.0
    with open(args.buttons_file, "w", encoding="utf-8") as f:
        json.dump({"centers": [list(map(float, p)) for p in pts], "radius": radius,
                   "size": [int(shape[1]), int(shape[0])]}, f, indent=2)
    print("버튼 보정 완료 → %s (자리 반지름 %.0f픽셀)" % (args.buttons_file, radius))


def auto_find_buttons(cam, port, settle=0.9, frames=6):
    """자동 보정: 런처(127.0.0.1:port)에게 버튼을 하나씩 켜 달라고 하고, 카메라 화면에서 밝아진 자리를 찾음.
    「show 0」 = 모두 끔(검정), 「show 1~4」 = 그 버튼만 밝게. 모니터가 하나뿐이어도 클릭 없이 끝남.
    실패하면 None (그때는 손으로 클릭하는 보정 창을 띄움)."""
    sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)

    def show(n):
        for _ in range(3):   # UDP 가 빠질 때를 대비해 몇 번
            sock.sendto(("show %d" % n).encode("utf-8"), ("127.0.0.1", port))
            time.sleep(0.03)

    def grab():
        t_end = time.time() + settle
        while time.time() < t_end:   # 화면이 바뀌고 카메라 노출이 따라올 때까지 버림
            cam.read_color()
        acc, n = None, 0
        while n < frames:
            depth, ir, color = cam.read_color()
            if depth is None:
                continue
            g = cv2.cvtColor(color, cv2.COLOR_BGR2GRAY) if color is not None else ir
            g = g.astype(np.float32)
            acc = g if acc is None else acc + g
            n += 1
        return acc / n, depth.shape

    print("자동 보정: 런처가 버튼을 하나씩 켭니다. 바닥 위에서 비켜 주세요.")
    show(0)
    base, shape = grab()
    pts = []
    for i in range(1, 5):
        show(i)
        lit, _ = grab()
        diff = cv2.GaussianBlur(lit - base, (9, 9), 0)
        peak = float(diff.max())
        if peak < 18:
            print("  버튼 %d: 밝아진 자리를 못 찾았어요 (차이 %.0f)" % (i, peak))
            show(0)
            return None, shape
        m = (diff > peak * 0.5).astype(np.uint8)
        n, _, stats, cents = cv2.connectedComponentsWithStats(m)
        if n < 2:
            return None, shape
        j = 1 + int(np.argmax(stats[1:, cv2.CC_STAT_AREA]))
        area = int(stats[j, cv2.CC_STAT_AREA])
        pts.append((float(cents[j][0]), float(cents[j][1])))
        print("  버튼 %d: (%.0f, %.0f) 넓이 %d, 밝기 차이 %.0f" % (i, pts[-1][0], pts[-1][1], area, peak))
        show(0)
        base, _ = grab()   # 다음 버튼 비교용 검정 화면 (노출 변화 따라감)
    # 같은 자리를 두 번 찾았으면 실패
    for a in range(4):
        for b in range(a + 1, 4):
            if math.dist(pts[a], pts[b]) < 10:
                print("  버튼 %d, %d 가 같은 자리로 잡혔어요" % (a + 1, b + 1))
                return None, shape
    show(5)
    return pts, shape


def calibrate(args):
    buttons = args.calibrate_buttons
    cam = Camera(args.width, args.height, args.fps, color=True)
    cam.emitter(False)  # 점무늬 레이저를 꺼서 바닥에 비친 마커가 잘 보이게
    cam.auto_exposure()
    if buttons and args.auto:
        try:
            found, shape = auto_find_buttons(cam, args.launcher_port)
        except Exception as e:  # noqa: BLE001
            print("자동 보정 오류:", repr(e))
            found, shape = None, None
        if found:
            save_buttons(args, found, shape)
            cam.emitter(True)
            cam.close()
            return
        print("자동 보정이 안 돼서 손으로 클릭하는 보정 창을 띄웁니다.")
        try:
            sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
            sock.sendto(b"show 5", ("127.0.0.1", args.launcher_port))   # 손 보정용: 버튼 4개 모두 켬
        except OSError:
            pass
    avg = None   # 적외선 화면 잡음을 줄이려고 여러 장 평균
    show_color = True
    det = None
    pts = []
    state = {"click": None, "undo": False}

    def on_mouse(ev, x, y, flags, _):
        if ev == cv2.EVENT_LBUTTONDOWN:
            state["click"] = (x, y)
        elif ev == cv2.EVENT_RBUTTONDOWN:
            state["undo"] = True

    cv2.namedWindow("calibrate")
    cv2.setMouseCallback("calibrate", on_mouse)
    try:
        cv2.setWindowProperty("calibrate", cv2.WND_PROP_TOPMOST, 1)   # 전체 화면 게임 위에 보이게
    except Exception:  # noqa: BLE001
        pass
    if buttons:
        print("게임(조작: 버튼)을 띄워 두고, 카메라 화면에서 둥근 버튼(통) 가운데를 1→2→3→4 순서로 클릭하세요.")
        print("  " + " → ".join(BTN_KO) + "   (오른쪽 클릭: 되돌리기, q: 취소)")
        print("  버튼이 화면에 안 보이면: 버튼 위를 손바닥으로 누른 채 스페이스 (먼저 b 로 빈 바닥 기억)")
    else:
        print("게임에서 F2로 마커를 띄우고, 카메라 화면에서 마커 1→2→3→4 를 클릭하세요. (오른쪽 클릭: 되돌리기, q: 취소)")
        print("  마커가 화면에 안 보이면: 마커 위를 손바닥으로 누른 채 스페이스 (먼저 b 로 빈 바닥 기억)")
    bg_frames = 0
    try:
        while len(pts) < 4:
            depth, ir, color = cam.read_color()
            if depth is None:
                continue
            if det is None:
                det = TouchDetector(depth.shape)
            if bg_frames > 0:
                det.add_background(depth)
                bg_frames -= 1
                if bg_frames == 0:
                    det.finish_background()
                    print("  빈 바닥을 기억했습니다.")
            if color is not None and show_color:
                view = color.copy()
                # 컬러 카메라가 안 보는 가장자리(검정)는 적외선으로 채움
                if view.shape[:2] != ir.shape[:2]:
                    view = cv2.resize(view, (ir.shape[1], ir.shape[0]))
            else:
                f = ir.astype(np.float32)
                avg = f if avg is None or avg.shape != f.shape else avg * 0.8 + f * 0.2
                g = cv2.normalize(avg, None, 0, 255, cv2.NORM_MINMAX).astype(np.uint8)
                g = cv2.createCLAHE(clipLimit=2.0, tileGridSize=(8, 8)).apply(cv2.GaussianBlur(g, (5, 5), 0))
                view = cv2.cvtColor(g, cv2.COLOR_GRAY2BGR)
            blobs = []
            if det.bg is not None and bg_frames == 0:
                blobs, _ = det.detect(depth, args_val(args, "min_h"), args_val(args, "max_h"), args_val(args, "min_area"))
                for b in blobs[:1]:
                    cv2.circle(view, (int(b[0]), int(b[1])), 14, (0, 255, 255), 2)
            for i, p in enumerate(pts):
                c = COLORS[i] if buttons else (0, 255, 0)
                cv2.drawMarker(view, (int(p[0]), int(p[1])), c, cv2.MARKER_CROSS, 26, 2)
                cv2.putText(view, str(i + 1), (int(p[0]) + 8, int(p[1]) - 8), cv2.FONT_HERSHEY_SIMPLEX, 0.8, c, 2)
            what = ("Click center of button " + BTN[len(pts)]) if buttons else ("Click marker %d" % (len(pts) + 1))
            for col, th in (((0, 0, 0), 4), ((255, 255, 255), 1)):
                cv2.putText(view, what, (10, 28), cv2.FONT_HERSHEY_SIMPLEX, 0.6, col, th)
                cv2.putText(view, "right click: undo   v: color/IR   b: floor   SPACE: touch   q: quit",
                            (10, 52), cv2.FONT_HERSHEY_SIMPLEX, 0.5, col, th)
            cv2.imshow("calibrate", view)
            key = cv2.waitKey(1) & 0xFF
            try:
                if cv2.getWindowProperty("calibrate", cv2.WND_PROP_VISIBLE) < 1:
                    print("창을 닫아서 보정을 취소했습니다 (저장 안 됨).")
                    return
            except cv2.error:
                return
            if key == ord("q"):
                print("취소했습니다.")
                return
            if key == ord("v"):
                show_color = not show_color
            if key == ord("b"):
                cam.emitter(True)
                det.begin_background()
                bg_frames = 45
                print("  빈 바닥 기억 중… (바닥에서 비켜 주세요)")
            if key == ord(" ") and blobs:
                pts.append((blobs[0][0], blobs[0][1]))
                print("  마커 %d: 터치 (%.1f, %.1f)" % (len(pts), blobs[0][0], blobs[0][1]))
            if state["click"] is not None:
                pts.append(state["click"])
                print("  마커 %d: 클릭 (%d, %d)" % (len(pts), state["click"][0], state["click"][1]))
                state["click"] = None
            if state["undo"]:
                state["undo"] = False
                if pts:
                    pts.pop()
        if buttons:
            save_buttons(args, pts, depth.shape)
            return
        markers = marker_viewports(args.aspect)
        H = cv2.getPerspectiveTransform(np.array(pts, dtype=np.float32), np.array(markers, dtype=np.float32))
        with open(args.calib, "w", encoding="utf-8") as f:
            json.dump({"H": H.tolist(), "camera_points": pts, "markers": markers, "aspect": args.aspect,
                       "size": [int(depth.shape[1]), int(depth.shape[0])]}, f, indent=2)
        print("보정 완료 →", args.calib)
    finally:
        cam.emitter(True)
        cam.close()
        cv2.destroyAllWindows()


def args_val(args, key):
    return getattr(args, "_settings")[key]


# ---------------------------------------------------------------------------- 실행
def run(args):
    with_pid_file(_run, args)


def with_pid_file(fn, args):
    # 런처가 끌 수 있게 내 프로세스 번호를 남김
    pid_file = os.path.join(HERE, "touch.pid")
    try:
        with open(pid_file, "w") as f:
            f.write(str(os.getpid()))
    except OSError:
        pid_file = None
    try:
        fn(args)
    finally:
        if pid_file and os.path.exists(pid_file):
            try:
                with open(pid_file) as f:
                    mine = f.read().strip() == str(os.getpid())
                if mine:
                    os.remove(pid_file)
            except OSError:
                pass


def _run(args):
    H, cal_aspect = load_calib(args.calib)
    aspect = cal_aspect or args.aspect
    cam = Camera(args.width, args.height, args.fps)
    cam.emitter(True)
    s = args._settings
    sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    target = (args.host, args.port)
    det = None
    tracker = Tracker(args.max_points, args.match)
    smooth = {}
    bg_frames = args.bg_frames
    frames, t0 = 0, time.time()
    last_send = 0.0
    last_parent_check = 0.0
    last_snap = 0.0

    zones = None
    zone_scale_now = 1.0
    buttons = args.mode == "buttons"
    area_key = "zone_area" if buttons else "min_area"
    def open_window():
        cv2.namedWindow("touch")
        cv2.createTrackbar("min h mm", "touch", int(s["min_h"]), 100, lambda v: None)
        cv2.createTrackbar("max h mm", "touch", int(s["max_h"]), 400, lambda v: None)
        cv2.createTrackbar("min area", "touch", int(s[area_key]), 1000 if buttons else 2000, lambda v: None)
        cv2.createTrackbar("noise x10", "touch", int(round(s["noise_k"] * 10)), 100, lambda v: None)
        if buttons:
            cv2.createTrackbar("zone size %", "touch", int(round(s["zone_scale"] * 100)), 200, lambda v: None)
        try:
            cv2.setWindowProperty("touch", cv2.WND_PROP_TOPMOST, 1)
        except Exception:  # noqa: BLE001
            pass

    def close_window():
        try:
            cv2.destroyWindow("touch")
            cv2.waitKey(1)
        except cv2.error:
            pass

    show = bool(args.show)
    if show:
        open_window()

    # 런처가 보내는 명령 (127.0.0.1:7778): "show 1" / "show 0" 카메라 창 보이기·숨기기, "rebg" 빈 바닥 다시 기억, "quit" 끝
    cmd = None
    try:
        cmd = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
        cmd.bind(("127.0.0.1", args.cmd_port))
        cmd.setblocking(False)
    except OSError as e:
        print("[알림] 명령 포트 %d 를 열지 못했습니다: %s" % (args.cmd_port, e))
        cmd = None

    def relearn():
        det.begin_background()
        tracker.tracks.clear()
        if zones is not None:
            for i in range(4):
                if zones.on[i]:
                    sock.sendto(("B%d 0\n" % (i + 1)).encode("utf-8"), target)
            zones.on = [False] * 4
        print("빈 바닥 다시 기억 중… 비켜 주세요.")
        return args.bg_frames
    print("방식:", "4개 둥근 버튼 자리만" if buttons else "원 안 어디든 (최대 %d곳)" % args.max_points)
    print("전송 → %s:%d   (b: 빈 바닥 다시 기억, s: 설정 저장, q: 종료)" % target)
    print("빈 바닥 기억 중… 바닥 위(화면 안)에서 비켜 주세요.")
    try:
        while True:
            depth, ir = cam.read()
            if depth is None:
                continue
            now = time.time()
            # 런처 명령
            quit_now = False
            while cmd is not None:
                try:
                    msg = cmd.recv(256).decode("utf-8", "replace").strip().lower()
                except (BlockingIOError, OSError):
                    break
                if msg == "show 1" and not show:
                    show = True
                    open_window()
                elif msg == "show 0" and show:
                    show = False
                    close_window()
                elif msg == "rebg" and det is not None:
                    bg_frames = relearn()
                elif msg == "quit":
                    quit_now = True
            if quit_now:
                print("런처가 끄라고 해서 끝냅니다.")
                break
            if args.parent_pid and now - last_parent_check > 1.0:
                last_parent_check = now
                if not parent_alive(args.parent_pid):
                    print("게임이 꺼져서 터치 인식도 끝냅니다.")
                    break
            if det is None:
                det = TouchDetector(depth.shape)
                if buttons:
                    btn = load_buttons(args.buttons_file)
                    if btn is None:
                        print("[알림] touch_buttons.json 이 없어 마커 보정으로 버튼 자리를 계산합니다. touch_calibrate.bat 로 버튼을 직접 찍으면 더 정확해요.")
                    zones = Zones(depth.shape, H, aspect, btn, s["zone_scale"])
                    zone_scale_now = s["zone_scale"]
                    print("버튼 자리 넓이(픽셀):", zones.area)
                if H is not None and not buttons:
                    Hinv = np.linalg.inv(H)
                    poly = cv2.perspectiveTransform(np.array([circle_viewports(aspect)], dtype=np.float64), Hinv)[0]
                    det.set_roi_polygon(poly)
            if show:
                try:
                    closed = cv2.getWindowProperty("touch", cv2.WND_PROP_VISIBLE) < 1
                except cv2.error:
                    closed = True
                if closed:
                    if args.parent_pid:
                        # 런처가 켠 경우: 창만 숨기고 터치 인식은 계속
                        show = False
                        print("카메라 창을 숨겼습니다 (터치 인식은 계속).")
                    else:
                        print("창을 닫아서 끝냅니다.")
                        break
            if show:
                s["min_h"] = max(1, cv2.getTrackbarPos("min h mm", "touch"))
                s["max_h"] = max(s["min_h"] + 5, cv2.getTrackbarPos("max h mm", "touch"))
                s[area_key] = max(5, cv2.getTrackbarPos("min area", "touch"))
                s["noise_k"] = cv2.getTrackbarPos("noise x10", "touch") / 10.0
                if buttons:
                    s["zone_scale"] = max(0.3, cv2.getTrackbarPos("zone size %", "touch") / 100.0)
                    if zones is not None and abs(s["zone_scale"] - zone_scale_now) > 1e-3:
                        old_on = zones.on
                        zones = Zones(depth.shape, H, aspect, load_buttons(args.buttons_file), s["zone_scale"])
                        zones.on = old_on
                        zone_scale_now = s["zone_scale"]

            if bg_frames > 0:
                det.add_background(depth)
                bg_frames -= 1
                if bg_frames == 0:
                    det.finish_background()
                    print("빈 바닥을 기억했습니다. 이제 터치를 보냅니다.")
                    if zones is not None:
                        for i in range(4):
                            zm = zones.masks[i]
                            bgz, nz = det.bg[zm], det.noise[zm]
                            ok = nz < 1e5
                            print("  버튼 %d 자리: 넓이 %d픽셀, 깊이 있는 점 %.0f%%, 바닥까지 %.0fmm, 잡음 %.1fmm" % (
                                i + 1, int(zm.sum()), 100.0 * ok.mean() if zm.any() else 0,
                                float(np.median(bgz[ok])) if ok.any() else 0, float(np.median(nz[ok])) if ok.any() else 0))
                blobs, hmap = [], None
            elif buttons:
                tmask, hmap = det.mask(depth, s["min_h"], s["max_h"], s["noise_k"], open_px=3)
                blobs = []
            else:
                blobs, hmap = det.detect(depth, s["min_h"], s["max_h"], s["min_area"], args.max_points, s["noise_k"])

            lines = []
            if buttons:
                if hmap is not None:
                    pressed, released = zones.update(tmask, s["zone_area"])
                    for i in pressed:
                        print("버튼 %d 누름" % (i + 1))
                    for i in released:
                        lines.append("B%d 0" % (i + 1))
                # 게임에는 「몇 번 버튼이 눌려 있음」을 그대로 보냄 (투사 위치·크기 보정과 상관없이 정확)
                for i in range(4):
                    if zones is not None and zones.on[i]:
                        lines.append("B%d 1" % (i + 1))
                gone = []
            else:
                gone = tracker.update(blobs, now)
            for tid, t in (sorted(tracker.tracks.items()) if not buttons else []):
                vx, vy = to_viewport(H, (depth.shape[1], depth.shape[0]), t["x"], t["y"])
                if tid in smooth and not t.get("new"):
                    sx, sy = smooth[tid]
                    k = s["smooth"]
                    vx, vy = sx + (vx - sx) * k, sy + (vy - sy) * k
                t["new"] = False
                smooth[tid] = (vx, vy)
                if 0 <= vx <= 1 and 0 <= vy <= 1:
                    lines.append("%d %.4f %.4f" % (tid, vx, vy))
            for tid in gone:
                smooth.pop(tid, None)
                lines.append("%d -1 -1" % tid)
            if lines:
                sock.sendto(("\n".join(lines) + "\n").encode("utf-8"), target)
                last_send = now
            frames += 1

            if show:
                if hmap is None:
                    view = cv2.cvtColor(cv2.equalizeHist(ir), cv2.COLOR_GRAY2BGR)
                    cv2.putText(view, "learning empty floor...", (10, 60), cv2.FONT_HERSHEY_SIMPLEX, 0.9, (0, 220, 255), 2)
                else:
                    hm = np.clip(hmap / max(1.0, s["max_h"] * 2.0) * 255.0, 0, 255).astype(np.uint8)
                    view = cv2.applyColorMap(hm, cv2.COLORMAP_TURBO)
                    gray = cv2.cvtColor(cv2.equalizeHist(ir), cv2.COLOR_GRAY2BGR)
                    view = cv2.addWeighted(view, 0.55, gray, 0.45, 0)
                    if buttons:
                        red = view.copy()
                        red[tmask > 0] = (0, 0, 255)
                        view = cv2.addWeighted(view, 0.5, red, 0.5, 0)
                    if det.roi is not None:
                        cnts, _ = cv2.findContours(det.roi.copy(), cv2.RETR_EXTERNAL, cv2.CHAIN_APPROX_SIMPLE)
                        cv2.drawContours(view, cnts, -1, (255, 255, 255), 1)
                if zones is not None:
                    for i in range(4):
                        c = COLORS[i]
                        if zones.on[i]:
                            over = view.copy()
                            cv2.fillPoly(over, [zones.polys[i]], c)
                            view = cv2.addWeighted(view, 0.55, over, 0.45, 0)
                        cv2.polylines(view, [zones.polys[i]], True, c, 3 if zones.on[i] else 1)
                        p = zones.polys[i].mean(axis=0).astype(int)
                        cv2.putText(view, "%d:%d" % (i + 1, zones.counts[i]), (int(p[0]) - 18, int(p[1]) + 6),
                                    cv2.FONT_HERSHEY_SIMPLEX, 0.55, (255, 255, 255), 2)
                for tid, t in tracker.tracks.items():
                    c = COLORS[(tid - 1) % len(COLORS)]
                    cv2.circle(view, (int(t["x"]), int(t["y"])), 16, c, 3)
                    cv2.putText(view, str(tid), (int(t["x"]) + 18, int(t["y"])), cv2.FONT_HERSHEY_SIMPLEX, 0.8, c, 2)
                fps = frames / max(1e-3, now - t0)
                ntouch = sum(zones.on) if zones is not None else len(tracker.tracks)
                if buttons and not os.path.exists(args.buttons_file):
                    for col, th in (((0, 0, 0), 4), ((0, 220, 255), 2)):
                        cv2.putText(view, "Buttons not calibrated: run touch_calibrate.bat", (10, view.shape[0] - 14),
                                    cv2.FONT_HERSHEY_SIMPLEX, 0.6, col, th)
                cv2.putText(view, "%.0f fps  touches:%d  h %d-%dmm%s" % (fps, ntouch, s["min_h"], s["max_h"],
                                                                            "" if H is not None else "  (NOT CALIBRATED)"),
                            (10, 28), cv2.FONT_HERSHEY_SIMPLEX, 0.6, (255, 255, 255), 2)
                cv2.imshow("touch", view)
                # 2초마다 화면과 버튼별 수치를 파일로 (원격 점검용)
                if now - last_snap > 2.0:
                    last_snap = now
                    try:
                        cv2.imwrite(os.path.join(HERE, "touch_view.jpg"), view)
                    except Exception:  # noqa: BLE001
                        pass
                    if zones is not None and hmap is not None:
                        hb = []
                        for i in range(4):
                            hz = hmap[zones.masks[i]]
                            hb.append("%d:%d점(높이 최대 %.0fmm)" % (i + 1, zones.counts[i], float(np.percentile(hz, 99)) if hz.size else 0))
                        print(time.strftime("%H:%M:%S"), "버튼별 떠 있는 점", "  ".join(hb),
                              "| 설정 h %d-%d, area %d, noise %.1f" % (s["min_h"], s["max_h"], s["zone_area"], s["noise_k"]))
                key = cv2.waitKey(1) & 0xFF
                if key == ord("q"):
                    break
                if key == ord("b"):
                    bg_frames = relearn()
                if key == ord("s"):
                    save_settings(args.settings, s)
    except KeyboardInterrupt:
        pass
    finally:
        cam.close()
        cv2.destroyAllWindows()


class Tee:
    """화면에 찍는 글을 touch_log.txt 에도 남김 (창이 닫혀도 무슨 일이 있었는지 볼 수 있게)"""

    def __init__(self, stream, f):
        self.stream, self.f = stream, f

    def write(self, t):
        try:
            if self.stream:
                self.stream.write(t)
        except Exception:  # noqa: BLE001
            pass
        self.f.write(t)
        self.f.flush()

    def flush(self):
        try:
            if self.stream:
                self.stream.flush()
        except Exception:  # noqa: BLE001
            pass


def check_step(step):
    """점검 한 단계 (따로 실행되는 프로세스 안에서). 라이브러리가 죽어도 다음 단계는 계속됨."""
    import pyrealsense2 as rs
    if step == "devices":
        devs = rs.context().query_devices()
        print("찾은 카메라:", devs.size())
        for i in range(devs.size()):
            d = devs[i]
            print(" 카메라", i + 1)
            for key, label in ((rs.camera_info.name, "이름"), (rs.camera_info.product_id, "제품"),
                               (rs.camera_info.serial_number, "일련번호"), (rs.camera_info.firmware_version, "펌웨어"),
                               (rs.camera_info.usb_type_descriptor, "USB")):
                print("  %s:" % label, d.get_info(key) if d.supports(key) else "?")
    elif step == "stream":
        pipe = rs.pipeline()
        prof = pipe.start()   # 카메라 기본 설정 그대로
        print("기본 설정으로 열림:", [str(s.stream_type()) + " %dx%d" % (s.as_video_stream_profile().width(),
                                                                   s.as_video_stream_profile().height())
                                  for s in prof.get_streams() if s.is_video_stream_profile()])
        for _ in range(15):
            pipe.wait_for_frames(3000)
        pipe.stop()
        print("기본 영상 OK")
    elif step == "touch":
        cam = Camera(848, 480, 30)
        print("터치용 설정으로 열림. 영상 30장 받는 중...")
        depth = None
        for _ in range(30):
            depth, _ir = cam.read()
        cam.close()
        ok = depth[depth > 0]
        print("터치용 영상 OK: 깊이 %dx%d, 바닥까지 거리(가운데 값) 약 %.0f mm, 깊이 있는 점 %.0f%%" % (
            depth.shape[1], depth.shape[0], float(np.median(ok)) if ok.size else 0, 100.0 * ok.size / depth.size))


def check():
    """설치·카메라 점검. 단계마다 따로 실행해서, 어느 단계가 왜 멈추는지 남김."""
    import subprocess
    print("파이썬:", sys.version.split()[0], sys.executable)
    print("OpenCV:", cv2.__version__, " NumPy:", np.__version__)
    try:
        import pyrealsense2 as rs
        print("pyrealsense2:", getattr(rs, "__version__", "?"))
    except ImportError as e:
        print("[문제] pyrealsense2 가 없습니다 → setup_realsense.bat 를 실행하세요.", e)
        return
    for step, title in (("devices", "1) 카메라 정보 읽기"), ("stream", "2) 기본 설정으로 영상 받기"),
                        ("touch", "3) 터치용 설정(깊이+적외선)으로 영상 받기")):
        print("\n" + title)
        try:
            r = subprocess.run([sys.executable, "-X", "faulthandler", os.path.abspath(__file__), "--check-step", step],
                               cwd=HERE, capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=40)
            out = (r.stdout + r.stderr).strip()
            print(out if out else "(출력 없음)")
            if r.returncode != 0:
                print("[멈춤] 종료 코드 %d (0x%08X)" % (r.returncode, r.returncode & 0xFFFFFFFF))
        except subprocess.TimeoutExpired:
            print("[멈춤] 40초 안에 끝나지 않았습니다 (카메라 응답 없음)")


def main():
    if "--check-step" in sys.argv:   # 점검 단계 프로세스: 화면(파이프)으로만 출력
        try:
            sys.stdout.reconfigure(encoding="utf-8")
            sys.stderr.reconfigure(encoding="utf-8")
        except Exception:  # noqa: BLE001
            pass
        _main()
        return
    log_name = "touch_log_calibrate.txt" if any(a.startswith("--calibrate") for a in sys.argv) else "touch_log.txt"
    log = open(os.path.join(HERE, log_name), "w", encoding="utf-8")
    try:
        import faulthandler
        faulthandler.enable(file=log, all_threads=True)  # 라이브러리가 갑자기 죽어도 어디서인지 남김
    except Exception:  # noqa: BLE001
        pass
    sys.stdout = Tee(sys.stdout, log)
    sys.stderr = Tee(sys.stderr, log)
    print(time.strftime("%Y-%m-%d %H:%M:%S"), " ".join(sys.argv))
    try:
        _main()
    except SystemExit as e:
        if e.code not in (None, 0):
            print("[중단]", e.code)
        raise
    except Exception:  # noqa: BLE001
        import traceback
        traceback.print_exc()
        raise


def _main():
    ap = argparse.ArgumentParser(description="RealSense 바닥 터치 인식 → UDP")
    ap.add_argument("--width", type=int, default=848)
    ap.add_argument("--height", type=int, default=480)
    ap.add_argument("--fps", type=int, default=30)
    ap.add_argument("--host", default="127.0.0.1")
    ap.add_argument("--port", type=int, default=7777)
    ap.add_argument("--mode", choices=["buttons", "free"], default="buttons",
                    help="buttons: 4개 둥근 버튼 자리만 (기본), free: 원 안 어디든")
    ap.add_argument("--max-points", type=int, default=8, help="동시에 보낼 터치 수 (최대 8)")
    ap.add_argument("--match", type=float, default=70, help="프레임 사이 같은 터치로 이어볼 거리 (픽셀)")
    ap.add_argument("--bg-frames", type=int, default=60, help="빈 바닥을 기억할 프레임 수 (30fps 기준 2초)")
    ap.add_argument("--aspect", type=float, default=16 / 9, help="게임 화면 가로/세로 비율 (기본 16:9, 16:10이면 1.6)")
    ap.add_argument("--calib", default=os.path.join(HERE, "touch_calib.json"))
    ap.add_argument("--settings", default=os.path.join(HERE, "touch_settings.json"))
    ap.add_argument("--calibrate", action="store_true", help="마커 보정 (원 안 어디든 방식용, 마커 4개 클릭)")
    ap.add_argument("--calibrate-buttons", action="store_true", help="버튼 보정 (둥근 버튼 4개 가운데 클릭)")
    ap.add_argument("--buttons-file", default=os.path.join(HERE, "touch_buttons.json"))
    ap.add_argument("--auto", action="store_true", help="버튼 보정을 자동으로 (런처가 버튼을 하나씩 켜 줌)")
    ap.add_argument("--launcher-port", type=int, default=7779, help="자동 보정 때 런처에 보내는 포트")
    ap.add_argument("--show", action="store_true", help="카메라 화면과 조절 막대 보기")
    ap.add_argument("--check", action="store_true", help="설치·카메라 점검")
    ap.add_argument("--check-step", default=None, help=argparse.SUPPRESS)
    ap.add_argument("--cmd-port", type=int, default=7778, help="런처 명령을 받을 포트")
    ap.add_argument("--delay", type=float, default=0.0, help="시작 전에 기다릴 초 (카메라를 막 놓았을 때)")
    ap.add_argument("--parent-pid", type=int, default=0, help="이 프로그램이 꺼지면 같이 끝냄 (런처가 넣어 줌)")
    args = ap.parse_args()
    args.max_points = max(1, min(8, args.max_points))
    args._settings = load_settings(args.settings)
    if args.delay > 0:
        time.sleep(args.delay)
    if args.check_step:
        check_step(args.check_step)
    elif args.check:
        check()
    elif args.calibrate or args.calibrate_buttons:
        with_pid_file(calibrate, args)
    else:
        run(args)


if __name__ == "__main__":
    main()
