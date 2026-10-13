"""Screenshots and screen recordings for Periphery verification evidence.

  capture.py shot <out.png> [--region flyout|tray|screen] [--pad N]
  capture.py record <out.gif> --seconds S [--fps F] [--region flyout|tray|screen]

--region flyout (default) crops to the flyout window, with padding so the tray area below it
is visible too. "tray" is the bottom-right corner (tray icon, context menu, tooltip).
Recording samples the region at --fps (default 6) and writes an animated GIF; start it in the
background (`... &`), drive the UI with ui.ps1, then `wait`.
"""
import argparse
import ctypes
import sys
import time
from ctypes import wintypes

from PIL import ImageGrab

user32 = ctypes.windll.user32
user32.SetProcessDpiAwarenessContext(ctypes.c_void_p(-4))  # physical pixels, matches ui.ps1


def flyout_rect():
    """Bounding box of the visible Periphery flyout, or None if it's hidden."""
    found = []

    @ctypes.WINFUNCTYPE(wintypes.BOOL, wintypes.HWND, wintypes.LPARAM)
    def visit(hwnd, _):
        title = ctypes.create_unicode_buffer(64)
        user32.GetWindowTextW(hwnd, title, 64)
        if title.value == "Periphery" and user32.IsWindowVisible(hwnd):
            pid = wintypes.DWORD()
            user32.GetWindowThreadProcessId(hwnd, ctypes.byref(pid))
            r = wintypes.RECT()
            user32.GetWindowRect(hwnd, ctypes.byref(r))
            if r.right - r.left > 100:
                found.append((r.left, r.top, r.right, r.bottom))
        return True

    user32.EnumWindows(visit, 0)
    return found[0] if found else None


def screen_size():
    return user32.GetSystemMetrics(0), user32.GetSystemMetrics(1)


def region_box(region, pad):
    w, h = screen_size()
    if region == "screen":
        return None
    if region == "tray":
        return (max(0, w - 900), max(0, h - 520), w, h)
    rect = flyout_rect()
    if rect is None:  # hidden flyout: show where it would be, so "it closed" is visible
        return (max(0, w - 900), max(0, h - 1000), w, h)
    l, t, r, b = rect
    return (max(0, l - pad), max(0, t - pad), min(w, r + pad), h)


def grab(region, pad):
    return ImageGrab.grab(bbox=region_box(region, pad), all_screens=False)


def main():
    p = argparse.ArgumentParser()
    p.add_argument("mode", choices=["shot", "record"])
    p.add_argument("out")
    p.add_argument("--region", default="flyout", choices=["flyout", "tray", "screen"])
    p.add_argument("--pad", type=int, default=24)
    p.add_argument("--seconds", type=float, default=6)
    p.add_argument("--fps", type=float, default=6)
    a = p.parse_args()

    if a.mode == "shot":
        img = grab(a.region, a.pad)
        img.save(a.out)
        print(f"saved {a.out} {img.size[0]}x{img.size[1]}")
        return

    # Fix the box at the start so frames line up even if the flyout hides mid-recording.
    box = region_box(a.region, a.pad)
    frames, delay = [], 1.0 / a.fps
    end = time.time() + a.seconds
    while time.time() < end:
        started = time.time()
        frames.append(ImageGrab.grab(bbox=box))
        time.sleep(max(0, delay - (time.time() - started)))
    if not frames:
        sys.exit("no frames captured")
    # Halve big captures (full screen): GIFs of a 4K screen get huge. Keep the flyout readable.
    small = [f.resize((f.width // 2, f.height // 2)) if f.width > 1200 else f for f in frames]
    small[0].save(a.out, save_all=True, append_images=small[1:], duration=int(delay * 1000), loop=0, optimize=True)
    print(f"saved {a.out} {len(frames)} frames {small[0].size[0]}x{small[0].size[1]}")


if __name__ == "__main__":
    main()
