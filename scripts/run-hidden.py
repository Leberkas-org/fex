"""Runs a program on an invisible Windows desktop, so its windows never show up or take focus.

Usage: python scripts/run-hidden.py [--own-clipboard] <timeout seconds> <program> [arguments...]
--own-clipboard uses a separate window station, so the user's clipboard is neither read nor changed.
Prints the program's output and returns its exit code, or 124 after stopping it on timeout.
"""
import ctypes
import msvcrt
import os
import subprocess
import sys
import tempfile
from ctypes import wintypes as w

user32 = ctypes.WinDLL("user32", use_last_error=True)
kernel32 = ctypes.WinDLL("kernel32", use_last_error=True)


class StartupInfo(ctypes.Structure):
    _fields_ = [("cb", w.DWORD), ("reserved", w.LPWSTR), ("desktop", w.LPWSTR), ("title", w.LPWSTR),
                ("x", w.DWORD), ("y", w.DWORD), ("width", w.DWORD), ("height", w.DWORD),
                ("columns", w.DWORD), ("rows", w.DWORD), ("fill", w.DWORD), ("flags", w.DWORD),
                ("show", w.WORD), ("reserved_size", w.WORD), ("reserved2", ctypes.c_void_p),
                ("stdin", w.HANDLE), ("stdout", w.HANDLE), ("stderr", w.HANDLE)]


class ProcessInfo(ctypes.Structure):
    _fields_ = [("process", w.HANDLE), ("thread", w.HANDLE), ("pid", w.DWORD), ("tid", w.DWORD)]


user32.CreateDesktopW.restype = w.HANDLE
user32.CreateDesktopW.argtypes = [w.LPCWSTR, w.LPCWSTR, ctypes.c_void_p, w.DWORD, w.DWORD, ctypes.c_void_p]
user32.CloseDesktop.argtypes = [w.HANDLE]
user32.CreateWindowStationW.restype = w.HANDLE
user32.CreateWindowStationW.argtypes = [w.LPCWSTR, w.DWORD, w.DWORD, ctypes.c_void_p]
user32.GetProcessWindowStation.restype = w.HANDLE
user32.SetProcessWindowStation.argtypes = [w.HANDLE]
user32.GetUserObjectInformationW.argtypes = [w.HANDLE, ctypes.c_int, ctypes.c_void_p, w.DWORD, ctypes.c_void_p]
kernel32.CreateProcessW.argtypes = [w.LPCWSTR, w.LPWSTR, ctypes.c_void_p, ctypes.c_void_p, w.BOOL, w.DWORD,
                                    ctypes.c_void_p, w.LPCWSTR, ctypes.POINTER(StartupInfo), ctypes.POINTER(ProcessInfo)]
kernel32.WaitForSingleObject.argtypes = [w.HANDLE, w.DWORD]
kernel32.TerminateProcess.argtypes = [w.HANDLE, w.UINT]
kernel32.GetExitCodeProcess.argtypes = [w.HANDLE, ctypes.POINTER(w.DWORD)]
kernel32.SetHandleInformation.argtypes = [w.HANDLE, w.DWORD, w.DWORD]
kernel32.CloseHandle.argtypes = [w.HANDLE]


def create_desktop(own_clipboard: bool):
    """Returns the desktop handle and its full name."""
    name, station_name = "fex-hidden", "winsta0"
    previous = user32.GetProcessWindowStation()
    if own_clipboard:
        station = user32.CreateWindowStationW(None, 0, 0x10000000, None)
        if not station or not user32.SetProcessWindowStation(station):
            raise ctypes.WinError(ctypes.get_last_error())
        text = ctypes.create_unicode_buffer(256)
        user32.GetUserObjectInformationW(station, 2, text, ctypes.sizeof(text), None)
        station_name = text.value
    try:
        desktop = user32.CreateDesktopW(name, None, None, 0, 0x10000000, None)
        if not desktop:
            raise ctypes.WinError(ctypes.get_last_error())
        return desktop, station_name + "\\" + name
    finally:
        user32.SetProcessWindowStation(previous)


def main() -> int:
    arguments = sys.argv[1:]
    own_clipboard = arguments[0] == "--own-clipboard"
    if own_clipboard:
        arguments = arguments[1:]
    timeout, command = float(arguments[0]), [os.path.abspath(arguments[1]), *arguments[2:]]
    desktop, desktop_name = create_desktop(own_clipboard)
    try:
        with tempfile.TemporaryFile() as output:
            handle = msvcrt.get_osfhandle(output.fileno())
            kernel32.SetHandleInformation(handle, 1, 1)
            startup = StartupInfo(cb=ctypes.sizeof(StartupInfo), desktop=desktop_name, flags=0x100,
                                  stdout=handle, stderr=handle)
            process = ProcessInfo()
            line = ctypes.create_unicode_buffer(subprocess.list2cmdline(command))
            if not kernel32.CreateProcessW(None, line, None, None, True, 0x08000000, None, None,
                                           ctypes.byref(startup), ctypes.byref(process)):
                raise ctypes.WinError(ctypes.get_last_error())
            code = w.DWORD(124)
            if kernel32.WaitForSingleObject(process.process, int(timeout * 1000)) == 0:
                kernel32.GetExitCodeProcess(process.process, ctypes.byref(code))
            else:
                kernel32.TerminateProcess(process.process, 124)
                kernel32.WaitForSingleObject(process.process, 5000)
            kernel32.CloseHandle(process.thread)
            kernel32.CloseHandle(process.process)
            output.seek(0)
            sys.stdout.buffer.write(output.read())
            return code.value
    finally:
        user32.CloseDesktop(desktop)


if __name__ == "__main__":
    sys.exit(main())
