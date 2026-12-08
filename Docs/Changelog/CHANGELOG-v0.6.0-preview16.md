# Arcade League Bridge v0.6.0 — Preview 16

## Fix
- Pressing ENTER on the Challenge list could close and reopen the popup (it triggered RETAKE)
  instead of moving to score entry. A focused on-screen button was receiving ENTER before the
  popup's cabinet controls.
  - Cabinet keys are now read before any control on the popup sees them.
  - The RETAKE, REFRESH and SUBMIT buttons no longer take keyboard focus (they still work with
    the mouse and with their keys).
  - Moving through the list now focuses the selected Challenge card itself.
