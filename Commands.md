### Game and Feel 3.6 command guide

Use the host console. Type mode to see the menu, check to print current values and spike for network diagnostics without a restart. NumPad 1 still restarts and captures diagnostics. Choose teams manually. Presets do not restart a match. Allow the next spawn or round for new equipment and timers.

#### Sides

* ctr gives humans CT and returning T enemies. The C4 timer is 20 seconds. Defuse rounds are 22 minutes 15 seconds and hostage rounds are 1 minute.
* tr gives humans T and returning CT enemies. The C4 timer is 90 seconds. Defuse rounds are 1 minute and hostage rounds are 22 minutes 15 seconds.
* ct and t use those timers without respawns.
* ctnp and tnp remove pistols. ctnpr and tnpr also bring enemies back.
* base resets the preset. The previous long commands still work.

The four respawn presets finish with the same side action as NumPad 3. The next NumPad 3 press goes from CTR to returning CT enemies and from TR to normal timers with respawn off. NumPad 3 alone leaves kits independent.

#### PvP and teammate rewards

Choose ctpvp if the pro team plays CT or trpvp if it plays T. Both start at Economy 2. Bots follow the side they are on. Each round is three minutes with a 40 second bomb timer and no respawns. Reapply the matching preset after a side swap.

For a specific tier, type ctpvp1 through ctpvp4 or trpvp1 through trpvp4. These commands select both the economy and the starting equipment. NumPad 8 cycles through CT then T for each tier and finally Base. It preserves weapons and grenades. NumPad 3 changes the side rules and leaves rewards alone.

Each line gives starting money, cash limit, teammate kill reward and automatic bot saving threshold in dollars.

* Economy 1   200 / 10000 / 500 / 500
* Economy 2   500 / 16000 / 1000 / 1000
* Economy 3   800 / 25000 / 1500 / 1500
* Economy 4   1200 / 40000 / 2000 / 2000

The beginner side gets 2.5 times the objective rewards. Bomb map elimination rewards stay equal. Base uses a 1000 teammate kill penalty. Set eco_zero or eco_20 for a manual bot saving threshold during the session. Use eco_auto to follow the selected tier again. Use eco_status to see the threshold.

#### Challenge presets for playtesting

* wick gives both teams Deagles, 20 percent vampirism and no random spread.
* survival puts CT pistols against returning T players with healing off.
* warfare gives both sides HE and flash grenades, stronger explosions and restricted gun purchases.
* boss expects one T against CT players. The boss starts with an AK and takes 35 percent of standard bullet damage to body and head. CT players start with pistols. Both have zero buy time and no starting grenades. Choose one T manually because the bonus applies to the whole team.
* siege gives CT players MP9s against returning T knife bots. Place bots on T before playing. This does not prevent every pickup.
* air removes random spread in the air and on the ground. Recoil remains. airoff restores ordinary spread. Adrenaline and presets can overwrite this setting.
