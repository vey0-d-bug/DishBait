# LeviathanPad

A small Windows plugin for the DualSense: fine vibration, adaptive triggers and rumble. Reading buttons and sticks stays with Unity.

`bash build.sh` tests the messages, builds `LeviathanPad.dll` and puts it in `Assets/_Project/Plugins/x86_64`. It needs g++ and MinGW-w64, no other library.

| | USB cable | Bluetooth |
|---|---|---|
| Fine vibration | Sent as sound on channels 3 and 4 of the controller's own sound output, found by its container id | Experimental: message `0x32`, 3 kHz, 8 bits. Off by default |
| Triggers | Message `0x02` | Experimental: message `0x31` |
| Rumble | Used when the sound output has fewer than four channels, is off, or is taken | Message `0x31`. This is the normal mode |

The code is our own. The message layouts are facts taken from public descriptions:
[Linux driver](https://github.com/torvalds/linux/blob/master/drivers/hid/hid-playstation.c), [SDL](https://github.com/libsdl-org/SDL/blob/main/src/joystick/hidapi/SDL_hidapi_ps5.c), [Microsoft's GameInput sample](https://github.com/microsoftconnect/GameInput/tree/main/companion/DualSense),
[trigger effects](https://gist.github.com/Nielk1/6d54cc2c00d2201ccb8c2720ad7538db), [Bluetooth haptics](https://github.com/LDsAragon/dualsense-control-haptics-bt).

Not tried on a controller yet. The messages, the checksum and the sample conversion are tested; the Windows calls have only been compiled.
