# Changelog

All notable changes to HeadsetPilot are documented here.
The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and the project adheres to [Semantic Versioning](https://semver.org/).

## [0.1.1] - 2026-12-05

### Fixed
- A refused audio switch no longer leaves automatic reconnection paused.
- Closing the app can no longer restart the reconnection loop.
- The control link is retried a few times when Windows reports the device back, without taking the audio.
- A warning is shown before switching to a third device, and an unconfirmed switch is explained.
- The Devices tab says why its list is empty.
- The notification area menu now opens on the first right-click.
- Switching audio to a device that is already connected (multipoint) no longer pauses automatic reconnection.
- Faster reconnection when only the direct RFCOMM channel works: it is now remembered and tried first.

## [0.1.0] — 2026-12-04

### Added
- Control of Bose headphones and earbuds from Windows: battery, noise cancelling, device
  settings, remembered devices and audio switching, depending on what the device supports.
- Connect and disconnect this PC, and automatic reconnection.
- Notification area icon with battery level.
- English and French interface.
- Diagnostics log, with Bluetooth addresses and device names hidden when copied.
