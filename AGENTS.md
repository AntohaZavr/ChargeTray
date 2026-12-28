# Working on ChargeTray

Read [the build and diagnostic guide](docs/technical.md) before changing the HID code.

- Keep README.md in English and README.ru.md in Russian. Update both for changes to setup, device coverage or menu behavior. The application UI is Russian. Some polling decisions currently match Russian error strings in Program.cs.
- Preserve the icon GUIDs and per-user settings. Keep at least one menu accessible. Avoid changing sign-in or pinning settings during automated checks.
- Keep HID requests scoped to known devices and validated layouts. Preserve report lengths, timeout handling and exclusive ownership of the cached headset handle. Document evidence for any additional receiver or firmware.
- Run the publish and check commands in the guide. CI expects two output lines without physical devices. For hardware changes, record which receivers and firmware you tested, including unplug/reconnect and wired mode. For UI changes verify both icons, low charge, visibility and exit.
- Keep reports, build output, machine paths, device serials and credentials out of commits. Review the staged diff. Publish only the Windows build from a successful run for the release commit and verify its assembly version against the tag.
