# Quality Standards

This project follows a set of engineering and product quality standards aimed at delivering a simple, reliable and accessible user experience.

The checks below are performed depending on the nature and scope of the project.

---

# Design principles

- User experience first
- Accessibility by design
- Lightweight and local-first
- Privacy-friendly
- No unnecessary dependencies
- Simple to maintain

---

# Review process

Releases are reviewed by hand and, where appropriate, with AI-assisted review workflows.

## Accessibility

Target: usable with the keyboard and assistive technologies. Typical checks include:

- Keyboard operation of every control
- Accessible names on controls
- State exposed to assistive technologies
- Color contrast
- High DPI display

Version 0.1 has not been tested with a screen reader, and contrast has not been measured.

---

## Security

- No embedded secrets or credentials
- No network access, no administrator rights
- Bounded parsing of data received from the device
- Confirmation before making a device discoverable
- Bluetooth addresses and names hidden in copied logs
- Pinned and least-privilege CI actions

The executable is not code-signed.

---

## Performance

- Executable size
- Resource leaks (fonts, icons, handles)
- Frequency of background Bluetooth calls

CPU, memory and battery impact have not been measured.

---

## Compatibility

- Windows 10 and 11
- Real hardware coverage is partial: see the README

---

## Code quality

- Code readability and consistent naming
- Testable logic separated from Windows code
- Automated tests for the protocol, reconnection rules and log masking
- Error handling and documentation review

The connection code and the interface have no automated tests.

---

# AI-assisted reviews

AI is used as an engineering assistant to help build and review the project. All final design, implementation and validation decisions remain manual.

---

# Scope

Not every check applies to every project.

The review process is adapted to the project's size, architecture and intended use.
