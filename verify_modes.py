"""Check CFG composition and transitions. This does not emulate CS2 gameplay."""
from pathlib import Path
import json
import re
import shlex

ROOT = Path(__file__).parent
CFG = ROOT / "payload" / "cfg"
BEFORE = ROOT / "verification" / "2026-12-06 Before combined modes" / "cfg"


class Config:
    def __init__(self, folder=CFG, unavailable=()):
        self.folder = folder
        self.unavailable = set(unavailable)
        self.aliases = {}
        self.values = {}
        self.binds = {}
        self.trace = []
        self.load("fenix")

    def load(self, name):
        for line in (self.folder / (name.removesuffix(".cfg") + ".cfg")).read_text(encoding="utf-8-sig").splitlines():
            line = line.strip()
            if not line or line.startswith("//"):
                continue
            if line.startswith("alias "):
                bits = shlex.split(line, comments=False)
                self.aliases[bits[1]] = bits[2]
            elif line.startswith("bind "):
                bits = shlex.split(line.split("//", 1)[0])
                self.binds[bits[1]] = bits[2]
            else:
                self.run(line)

    def run(self, body, depth=0):
        assert depth < 100, "Alias recursion"
        for command in body.split(";"):
            command = command.strip()
            if not command or command.startswith("//"):
                continue
            bits = shlex.split(command)
            if not bits:
                continue
            name, *args = bits
            self.trace.append(command)
            if name in self.unavailable:
                continue
            if name == "alias":
                self.aliases[args[0]] = " ".join(args[1:])
            elif name == "unbind":
                self.binds.pop(args[0], None)
            elif name == "exec":
                self.load(args[0])
            elif name == "incrementvar":
                variable, lower, upper, step = args
                value = float(self.values.get(variable, "0")) + float(step)
                if value > float(upper):
                    value = float(lower)
                elif value < float(lower):
                    value = float(upper)
                self.values[variable] = format(value, "g")
            elif name in self.aliases:
                self.run(self.aliases[name], depth + 1)
            elif name.startswith("fenix_"):
                raise AssertionError("Missing alias " + name)
            elif name not in {"echo", "play", "mp_warmup_end", "mp_restartgame"} and args:
                self.values[name] = " ".join(args)


console = {'mode_ct': 'fenix_mode_main_ct',
    'mode_ct_respawn_t': 'fenix_mode_main_r_ct',
    'mode_ct_no_pistols': 'fenix_mode_no_pistols_ct',
    'mode_ct_no_pistols_respawn_t': 'fenix_mode_no_pistols_r_ct',
    'mode_t': 'fenix_mode_main_t',
    'mode_t_respawn_ct': 'fenix_mode_main_r_t',
    'mode_t_no_pistols': 'fenix_mode_no_pistols_t',
    'mode_t_no_pistols_respawn_ct': 'fenix_mode_no_pistols_r_t'}
MODES = ["fenix_mode_base", *console.values()]
results = []


def check(condition, name):
    assert condition, name
    results.append(name)


def expect_mode(config, name):
    actual = config.values
    if name == "fenix_mode_base":
        expected = {
            "mp_damage_vampiric_amount": "0.3", "mp_startmoney": "800",
            "ammo_grenade_limit_default": "1", "ammo_grenade_limit_flashbang": "2",
            "ammo_grenade_limit_total": "4", "mp_weapons_allow_typecount": "2",
            "mp_respawn_on_death_ct": "0", "mp_respawn_on_death_t": "0",
            "mp_ct_default_grenades": "0", "mp_t_default_grenades": "0",
            "mp_ct_default_melee": "weapon_knife", "mp_t_default_melee": "weapon_knife",
            "mp_ct_default_secondary": "weapon_hkp2000", "mp_t_default_secondary": "weapon_glock",
            "mp_weapons_allow_pistols": "-1", "bot_allow_pistols": "1",
            "mp_roundtime_defuse": "1.92", "mp_roundtime_hostage": "1.92", "mp_c4timer": "40",
        }
    else:
        human = "ct" if name.endswith("_ct") else "t"
        bot = "t" if human == "ct" else "ct"
        banned = "no_pistols" in name
        no_respawn = "_r_" not in name
        expected = {
            "mp_damage_vampiric_amount": "0.2", "mp_hostages_max": "1",
            "ammo_grenade_limit_default": "5", "ammo_grenade_limit_flashbang": "5",
            "ammo_grenade_limit_total": "30", "mp_weapons_allow_typecount": "5",
            "mp_startmoney": "700" if banned else "450",
            "mp_" + human + "_default_grenades": "weapon_flashbang",
            "mp_" + bot + "_default_grenades": "0",
            "mp_" + bot + "_default_melee": "weapon_knife",
            "mp_" + human + "_default_melee": "weapon_knife",
            "mp_" + human + "_default_secondary": "0",
            "mp_" + bot + "_default_secondary": "0" if banned else "weapon_glock" if bot == "t" else "weapon_hkp2000",
            "mp_weapons_allow_pistols": "0" if banned else "-1",
            "bot_allow_pistols": "0" if banned else "1",
            "mp_respawn_on_death_" + human: "0",
            "mp_respawn_on_death_" + bot: "0" if no_respawn else "1",
            "mp_c4timer": "20" if human == "ct" else "90",
            "mp_roundtime_defuse": "22.25" if human == "ct" else "1",
            "mp_roundtime_hostage": "1" if human == "ct" else "22.25",
        }
    expected.update({"host_timescale": "1", "mp_taser_recharge_time": "1", "mp_weapons_allow_rifles": "-1", "bot_controllable": "0", "mp_defuser_allocation": "1", "mp_anyone_can_pickup_c4": "1"})
    expected.update({"mp_damage_scale_ct_head": "10" if name == "fenix_mode_base" else "5", "mp_damage_scale_t_head": "10" if name == "fenix_mode_base" else "5"})
    for key, value in expected.items():
        assert actual.get(key) == value, (name, key, actual.get(key), value)


for previous in MODES:
    for target in MODES:
        config = Config()
        config.run(previous)
        config.run(target)
        expect_mode(config, target)
        check(not any(c.startswith(('mp_restartgame ', 'mp_warmup_end', 'mp_swapteams', 'changelevel ')) for c in config.trace), previous + " to " + target + " preserves the match without restart or forced halftime")

config = Config()
for selected in MODES:
    config.run(selected)
    before = len(config.trace)
    config.run(config.binds["scancode92"])
    expect_mode(config, "fenix_mode_base")
    check(config.trace[before:].count("mp_restartgame 1") == 0, "NumPad 4 applies Base without restart after " + selected)
check(config.binds["scancode74"] == config.binds["scancode92"], "Home applies Base only, like NumPad 4")
check("scancode88" not in config.binds and "scancode76" not in config.binds and "fenix_mode_vanilla" not in config.aliases, "NumPad Enter and former vanilla shortcut are cleared; vanilla preset is removed")
menu = ["[BASE]", "mode_base", "[HUMANS CT]", *list(console)[:4], "[HUMANS T]", *list(console)[4:]]
for entry in ["mode_base", config.binds["scancode92"], config.binds["scancode74"], "mode_help", config.binds["scancode45"], *console]:
    cfg = Config()
    cfg.trace.clear()
    initial = cfg.values.copy()
    cfg.run(entry)
    base = entry in ("mode_base", "exec fenix_go")
    check(cfg.trace.count("clear") == int(base), entry + " correct clear behavior")
    if base or entry == "mode_help":
        lines = [c[5:] for c in cfg.trace if c.startswith("echo ")]
        check(lines[-len(menu):] == menu, entry + " exact menu")
        if base:
            check(cfg.trace.index("clear") < cfg.trace.index("fenix_apply") and lines[-len(menu)-1] == "[MODE] BASE", "Base order")
        else:
            check(cfg.values == initial, "Help only prints the menu")
for command, selected in console.items():
    check(config.aliases.get(command) == selected, command + " is the console entry point for " + selected)
    config.run(command)
    expect_mode(config, selected)
    check(not any(command in action or selected in action for action in config.binds.values()), command + " has no keyboard binding")
check(config.binds["scancode86"] == "fenix_blood_tribute_revolver" and config.binds["scancode87"] == "fenix_blood_tribute_deagle" and config.binds["scancode45"] == "fenix_base_bots", "Main minus restores original difficulty cycle; tribute keys stay distinct")

config.run('bot_eco_limit 0')
config.run(config.binds['scancode45'])
check(config.values['bot_difficulty'] == '3' and config.values['custom_bot_difficulty'] == '3' and config.values['bot_eco_limit'] == '0', 'First main minus emits diff3 while preserving a disabled economy threshold')
config.run(config.binds['scancode45'])
check(config.values['bot_difficulty'] == '5' and config.values['custom_bot_difficulty'] == '5' and config.values['bot_eco_limit'] == '0', 'Second main minus emits original diff5 commands without changing economy')
for mode in MODES:
    config.run(mode)
    check(config.values['bot_difficulty'] == '5' and config.values['bot_eco_limit'] == '0', mode + ' preserves selected bot difficulty and threshold')
config.run(config.binds['scancode45'])
check(config.values['bot_difficulty'] == '3', 'Main minus cycle survives mode changes')
for threshold in ['0','800','20000']:
    cfg = Config(); cfg.run('bot_eco_limit ' + threshold)
    for difficulty in ['3','5','3','5']:
        start = len(cfg.trace); cfg.run(cfg.binds['scancode45']); trace = cfg.trace[start:]
        check(cfg.values['bot_eco_limit'] == threshold and not any(c.startswith('bot_eco_limit ') for c in trace), 'Main minus diff' + difficulty + ' never writes economy threshold ' + threshold)
        check('echo [BASE] diff' + difficulty in trace, 'Main minus retains diff' + difficulty + ' console echo at threshold ' + threshold)
cfg = Config()
for vamp,health,head in [('off','0','1'),('010','0.1','2'),('015','0.15','3'),('020','0.2','5'),('030','0.3','10'),('050','0.5','20')]:
    start = len(cfg.trace); cfg.run('fenix_vamp_' + vamp)
    check(cfg.values['mp_damage_vampiric_amount'] == health and cfg.values['mp_damage_scale_ct_head'] == head and cfg.values['mp_damage_scale_t_head'] == head, 'Vampirism ' + health + ' sets head multiplier ' + head + ' for both teams')
    check(any(('HSx' + head) in c for c in cfg.trace[start:]) if vamp != 'off' else 'echo [VAMP] off' in cfg.trace[start:], 'Vampirism ' + health + ' console message matches its settings')
for team,keys in [('ct',['scancode47','scancode84']),('t',['scancode48','scancode85'])]:
    for key in keys:
        for quota in [0,1,7,30,31,32]:
            cfg = Config(); cfg.run('bot_quota ' + str(quota))
            cfg.run('bot_quota_mode match; mp_autoteambalance 1; mp_limitteams 2')
            start = len(cfg.trace); cfg.run(cfg.binds[key]); trace = cfg.trace[start:]
            check(cfg.values['bot_quota'] == str(quota + 1) and not any(c.startswith('bot_add') for c in trace), key + ' increases quota once from ' + str(quota) + ' without a second creation path')
            check(cfg.values['mp_autoteambalance'] == '0' and cfg.values['mp_limitteams'] == '0' and cfg.values['bot_quota_mode'] == 'normal' and cfg.values['bot_join_team'] == team.upper(), key + ' selects ' + team + ' and restores fixed quota rules')
cfg = Config(); cfg.run('fenix_kick_bots')
for team in ['ct','t','ct','ct','t']:
    before_quota = int(cfg.values['bot_quota'])
    cfg.run('fenix_add_' + team)
    check(int(cfg.values['bot_quota']) == before_quota + 1 and cfg.values['bot_join_team'] == team.upper(), 'Mixed additions request one ' + team + ' quota slot')
for team in ['ct','t']:
    cfg = Config(); cfg.run('bot_quota 7'); cfg.run('fenix_add_' + team + '5')
    check(cfg.values['bot_quota'] == '12', 'Five bot helper requests five quota slots for ' + team)
diagnostics = ['net_connections_stats', 'net_status', 'net_print_sdr_ping_times']
for key in ['scancode89']:
    cfg = Config(); start = len(cfg.trace); cfg.run(cfg.binds[key]); trace = cfg.trace[start:]
    check(trace.count('mp_restartgame 1') == 1 and trace.index('mp_restartgame 1') < trace.index('exec fenix_spike'), key + ' schedules the existing restart before optional diagnostics')
    check(all(command in trace for command in diagnostics) and trace.index('condump') > trace.index('echo [SPIKE] END'), key + ' captures all network diagnostics before saving the console')
cfg = Config(); start = len(cfg.trace); cfg.run(cfg.binds['scancode42'])
check(cfg.binds['scancode42'] == '' and len(cfg.trace) == start, 'Backspace clears the previous restart shortcut and executes no pack action')
for failed in [*diagnostics, 'mp_restartgame', 'condump']:
    cfg = Config(unavailable=[failed]); start = len(cfg.trace); cfg.run(cfg.binds['scancode89']); trace = cfg.trace[start:]
    check(trace[-1] == 'echo [SPIKE] Send the newest condump log. Use Open logs in Setup.', 'Ignoring unavailable ' + failed + ' does not interrupt the remaining static command sequence')
cfg = Config()
check(not any(command in cfg.trace for command in diagnostics + ['condump']), 'Loading the pack does not run diagnostic commands or write a console dump')
spike_lines = [line.strip() for line in (CFG / 'fenix_spike.cfg').read_text().splitlines() if line.strip() and not line.startswith('//')]
check(not any(';' in line or line.startswith(('alias ', 'bind ')) for line in spike_lines), 'Optional diagnostic file keeps independent commands on separate lines')

for selected in ["fenix_mode_main_ct", "fenix_mode_main_t"]:
    for action in ["fenix_side_mode_ct", "fenix_side_mode_t", "fenix_side_mode_off"]:
        config = Config()
        config.run(selected)
        equipment = {k: v for k, v in config.values.items() if "default_" in k or k.startswith("bot_allow_") or k.startswith("mp_weapons_allow_")}
        config.run(action)
        check(all(config.values[k] == v for k, v in equipment.items()), action + " preserves weapons and kit after " + selected)

economies = ["fenix_eco_preset_default"] + ["fenix_eco_preset_" + str(level) + "_" + team for level in range(1, 5) for team in ["ct", "t"]]
for economy in economies:
    config = Config()
    config.run("fenix_mode_no_pistols_ct")
    equipment = {k: v for k, v in config.values.items() if "default_" in k or k.startswith("bot_allow_") or k.startswith("mp_weapons_allow_")}
    config.run(economy)
    check(all(config.values[k] == v for k, v in equipment.items()), economy + " preserves weapon choices")
    original = Config(BEFORE)
    original.run(economy)
    old_money = {k: v for k, v in original.values.items() if k.startswith("cash_") or k == "mp_startmoney"}
    check(all(config.values.get(k) == v for k, v in old_money.items()), economy + " retains every original economic amount")

for team in ["ct", "t"]:
    for variant in ["", "_no_pistols"]:
        normal, respawn = Config(), Config()
        cmd = "mode_" + team + variant
        enemy = "t" if team == "ct" else "ct"
        normal.run(cmd)
        respawn.run(cmd + "_respawn_" + enemy)
        differences = {k for k in normal.values | respawn.values if normal.values.get(k) != respawn.values.get(k)}
        check(differences == {"mp_respawn_on_death_" + enemy}, cmd + " differs only in the enemy respawn flag")

for selected in MODES[1:]:
    for action in ["exec fenix_off"]:
        config = Config()
        config.run(selected)
        config.run(action)
        check(all(config.values[key] == "1.92" for key in ["mp_roundtime", "mp_roundtime_defuse", "mp_roundtime_hostage"]) and config.values["bot_controllable"] == "1", action + " restores round timers and normal bot control after " + selected)

for path in CFG.glob("*.cfg"):
    check(path.stat().st_size < 8192, path.name + " stays within the package size guard")
active_lines = [line for path in CFG.glob('*.cfg') for line in path.read_text(encoding='utf-8-sig').splitlines() if line.strip() and not line.lstrip().startswith('//')]
check(max(len(line.encode('utf-8')) for line in active_lines) <= 256, "Every active console line stays within the 256 byte local guard")
config = Config()
for name, body in config.aliases.items():
    assert len(name) < 32, "Alias name too long: " + name
    for command in body.split(";"):
        first = command.strip().split()[0] if command.strip() else ""
        assert not first.startswith("fenix_") or first in config.aliases, (name, first)
check(True, "All FENIX alias references resolve and alias names fit")

output = {"kind": "static CFG composition checks, not a live game test", "checks": len(results), "passed": results}
(ROOT / "verification" / "Combined mode checks.json").write_text(json.dumps(output, ensure_ascii=False, indent=2), encoding="utf-8")
print("PASS", len(results), "static CFG composition checks")
