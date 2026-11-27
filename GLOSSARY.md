# Periphery

A Windows tray app that configures the user's own mouse, keyboard and headset in place of each brand's own software.

## Language

### Software

**Vendor app**:
The brand's own configuration software for a device, such as ATK HUB, MCHOSE HUB or Akko Cloud. Periphery's **Protocol** knowledge is recovered from it.
_Avoid_: driver, vendor driver, hub

**OS driver**:
A Windows-side component a **Vendor app** installs, which a **Protocol** may have to go through, such as the C-Media driver.
_Avoid_: driver, kernel driver

**Driver**:
Periphery's own code that speaks one **Protocol** to a device.
_Avoid_: backend, handler, Akko Cloud Driver (that is a **Vendor app**)

### Hardware

**Protocol**:
The wire format a device or its **Dongle** understands, such as Compx, EVision, C-Media or Rongyuan ry5088.
_Avoid_: family, codec

**Dongle**:
The 2.4G USB receiver a wireless device pairs with. It is distinct from the device paired to it, and it can be present while that device is asleep or off.
_Avoid_: receiver, adapter
