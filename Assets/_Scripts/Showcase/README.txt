BOSS / FEATURE SHOWCASE  (GameScene1)

Everything is on ONE scene object: "BossShowcase" (component BossFight).
  - Disable/delete that object  -> GameScene1 plays exactly like before (GameDirector is only switched off while it is active).

Controls: LMB/RMB shoot (a black bomb ball sometimes replaces a colour in your inventory: shoot it within 3 s or it blows up in your hand) | ESC menu.

To remove the feature completely:
  1. Delete the "BossShowcase" object from GameScene1.
  2. Delete the folder Assets/_Scripts/Showcase.
  3. Remove every block marked  // [SHOWCASE]  in:
       PlayerScript.cs   (public Shoot + LeftColor/RightColor - harmless to keep)
       Projectile.cs     (two blocks before "if (surface && ...)")
       TargetManagement.cs (ExplodeAt / ClearAll helper region)
       BallPalette.cs    (Bomb constant; Get/Apply special case - harmless to keep)
  (or simply `git checkout` those four files).

Tunables are public fields on BossFight (boss health, bomb fuse/radius/damage, chain on/off, start meter...).
