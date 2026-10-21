Add a new roguelike upgrade: $ARGUMENTS

Follow the existing pattern in Assets/Scripts/Game/UpgradeSystem.cs exactly:
- Add an entry to PopulateDefaultUpgrades() (name, description, type, value,
  maxStacks). Add a new UpgradeType value only if no existing one fits.
- Put its effect behind a GetXxx(clientId) accessor on UpgradeSystem, and
  apply it on the server (or the owner, for movement), never trusting the client.
- State which category it belongs to (Mining / Movement / Utility / Sabotage)
  and update README.md's upgrade list.
- Then tell me exactly what to test in play mode.

Do not create or edit any prefab, scene, or .asset file yourself.
