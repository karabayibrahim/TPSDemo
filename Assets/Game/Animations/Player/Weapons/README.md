# Weapon animation profiles

The scene player uses `Pistol.asset`. RMB aiming and firing select the directional `Weapon Aim Locomotion` blend tree; ordinary movement and shoot dodges retain their own states. Pistol clips are copied in place from `Pistol_Handgun Locomotion Pack`; the motor supplies movement.

To add Rifle, Shotgun, or another weapon:

1. Create a City > Weapon Animation Profile asset and select its weapon type.
2. Create an Animator Override Controller based on `CityPlayer.controller`. Replace the `Weapon Aim Idle`, `Weapon Walk Forward/Backward`, `Weapon Run Forward/Backward`, and `Weapon Strafe Left/Right` clips with humanoid, looping, in-place clips for that weapon. Strafe clips are used at walking and running speeds.
3. Assign that controller to the profile. Adjust aim reach, support-hand offset (X = right, Y = up, Z = forward relative to aim), and hand rotations for the weapon grip. Keep the weapon model and muzzle attached to the right hand with matching grip orientation.
4. The weapon equip system calls `CityPlayerCombat.EquipWeaponAnimation(profile)`. Passing null restores ordinary locomotion. This API changes animation and grip settings; the equip system supplies the corresponding weapon model and muzzle.

The override controller must retain the CityPlayer states and parameters so jump, dodge, and recovery continue to work. Do not override dodge clips unless supplying suitable replacement dodge animations.

`Tools > Player > Configure Weapon Locomotion` rebuilds generated Pistol clips and the shared blend tree. `Tools > Player > Validate TPS In Play Mode` checks directional aiming, profile swaps, movement, shooting, and eight-way shoot dodges.
