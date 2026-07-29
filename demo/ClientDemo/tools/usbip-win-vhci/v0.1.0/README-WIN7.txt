usbip-win v0.1.0 Win7-target build
==================================

Changes vs default GitHub Win10 build:
  - driver stub/vhci/lib: TargetVersion = Windows7, KMDF 1.11
  - userspace: WINVER/_WIN32_WINNT = 0x0601

Both packages require test signing:
  1. Import usbip_test.pfx (password: usbip) to LocalMachine Root + TrustedPublisher
  2. bcdedit /set testsigning on && reboot

Built: 2026-07-10 18:15:41

VHCI client (business node import):
  usbip.exe attach -r <server-ip> -b <busid>
  usbip.exe port

VHCI driver build: OK
