"""Optional offline design tool. See Foley.md. The game and the bundle builder use the baked WAVs."""
import argparse
from functools import lru_cache
import math
from pathlib import Path
import subprocess
import wave
import zipfile

import numpy as np

parser = argparse.ArgumentParser()
parser.add_argument("archives", type=Path)
parser.add_argument("output", type=Path)
parser.add_argument("--ffmpeg", default="ffmpeg")
args = parser.parse_args()
rate = 48000
rng = np.random.default_rng(1212026)
rand = rng.uniform
tau = 2 * math.pi
banks = {}
for name in ("100-CC0-SFX_0.zip", "sfx_breaking_and_falling.zip", "Owlish Media Sound Effects.zip"):
    archive = zipfile.ZipFile(args.archives / name)
    for path in archive.namelist():
        if path.lower().endswith((".ogg", ".wav")):
            stem = Path(path).stem.split("__")[-1]
            banks[stem] = (archive, path)


def samples(seconds):
    return round(rate * seconds)


def timeline(seconds):
    return np.arange(samples(seconds)) / rate


def unit(y):
    return y / max(1e-10, np.sqrt(np.mean(y*y)))


def fade(t, a, b):
    u = np.clip((t-a)/(b-a), 0, 1)
    return u*u*(3-2*u)


def shape(t, attack, decay):
    return -np.expm1(-t/attack)*np.exp(-t/decay)


def rms_peak(signal, duration=.05):
    n = min(len(signal)-1, samples(duration))
    e = np.cumsum(signal*signal)
    return np.sqrt(max(1e-16, np.max(e[n:]-e[:-n])/n))


@lru_cache(None)
def recording(name):
    archive, path = banks[name]
    data = subprocess.check_output([args.ffmpeg, "-v", "error", "-i", "pipe:0", "-ac", "1",
                                    "-ar", str(rate), "-f", "f32le", "pipe:1"], input=archive.read(path))
    y = np.frombuffer(data, dtype="<f4").astype(float)
    y -= np.mean(y)
    # Drop room silence, keeping a short pre-roll before the first distinct movement.
    onset = np.flatnonzero(abs(y) > .046 * max(abs(y)))[0]
    return y[max(0, onset-samples(.012)):]


def filter_band(y, lo, hi):
    f = np.fft.rfftfreq(len(y), 1/rate)
    weight = (1-np.exp(-(f/lo)**4)) / np.sqrt(1+(f/hi)**6)
    return np.fft.irfft(np.fft.rfft(y)*weight, len(y))


def take(names, v, ratio, duration, bright=12500, reverse=False):
    choices = names.split()
    src = recording(choices[v % len(choices)])
    step = ratio * rand(.953, 1.048)
    idx = np.arange(0, min(len(src)-1, samples(duration)*step), step)
    y = np.interp(idx, np.arange(len(src)), src)
    if reverse:
        y = y[::-1]
    t = np.arange(len(y))/rate
    y = filter_band(y, 36, bright)
    y *= fade(t, 0, min(.0015,t[-1]*.05)) * (1-fade(t, max(.65*t[-1],t[-1]-.125), t[-1]))
    return y / rms_peak(y)


def place(target, layer, at):
    ix = samples(at)
    if ix < len(target):
        target[ix:ix+len(layer)] += layer[:len(target)-ix]


def air(t, center, width):
    freq = np.maximum(1, np.fft.rfftfreq(len(t), 1/rate))
    curve = np.exp(-.5*(np.log2(freq/center)/width)**2)
    noise = rng.normal(size=len(freq)) + 1j*rng.normal(size=len(freq))
    return unit(np.fft.irfft(noise*curve,len(t)))


def resonance(t, root, attack, decay, bend, spread):
    # Inharmonic membrane modes. Fast pitch movement only at the moment of impact.
    pitch = root*rand(.955,1.045)*(1+bend*np.exp(-t/.052)+.011*air(t,17,.73))
    phase = tau*np.cumsum(pitch)/rate
    y = np.zeros_like(t)
    for k, gain in [(1,1),(1.026,.38),(1.49+spread,.38),(2.012,.25),(2.92-spread,.18)]:
        y += gain*np.sin(k*phase+rand(-.75,.75))*np.exp(-t*(k-1)*.45/decay)
    y += .32*air(t,root*1.32,.51)
    y *= shape(t,attack,decay)
    return y/rms_peak(y)


def plate(t, v):
    # Unequal bending modes of a suspended iron plate. Close pairs beat slowly
    # after the short, much brighter contact has died away.
    y = np.zeros_like(t)
    for i, (hz, gain, decay) in enumerate([
            (104, .84, .125), (169, .68, .11), (323, .32, .104),
            (557, .33, .153), (565, .19, .185), (761, .27, .13),
            (878, .24, .19), (1231, .17, .102), (1783, .18, .085),
            (2369, .25, .047), (3446, .26, .032), (5231, .14, .022)]):
        freq = hz * (1.0, .976, 1.022, .992)[v]
        y += gain * np.sin(tau * freq * t + i * (v + .62)) * shape(t, .0012, decay * (1.55 if hz < 2000 else 1))
    return y / rms_peak(y)


def space(y, decay, amount):
    t = timeline(4*decay)
    ir = (air(t,510,1.47)+.44*air(t,3190,.91)*np.exp(-t/.115))*shape(t,.028,decay*.52)
    ir *= fade(t,.016,.044)
    size = 1 << (len(y)+len(ir)-1).bit_length()
    z = np.fft.irfft(np.fft.rfft(y,size)*np.fft.rfft(ir,size),size)[:len(y)]
    return y+amount*unit(z)*np.std(y)


def finish(key, v, y, level, bass, edge, loop=False):
    # Gentle, broad energy compensation between different takes of one material.
    f = np.fft.rfftfreq(len(y),1/rate)
    spec = np.fft.rfft(y)
    boundaries = (0,250,2000,24001)
    for _ in range(2):
        power = abs(spec)**2
        levels = [power[(f>=a)&(f<b)].sum()/power.sum() for a,b in zip(boundaries,boundaries[1:])]
        gains = np.sqrt(np.array([bass,1-bass-edge,edge])/np.maximum(levels,.00001))
        scale = np.interp(f,[0,152,431,1300,3020,20000],[gains[0]]*2+[gains[1]]*2+[gains[2]]*2)
        spec *= np.clip(scale,.48,1.95)
    y = np.fft.irfft(spec,len(y))
    if loop:
        y = unit(y)*10**(level/20)
        y = np.roll(y,-np.argmin(abs(y)+abs(y-np.roll(y,1))))
    else:
        t = np.arange(len(y))/rate
        y *= fade(t,0,.0007)*(1-fade(t,t[-1]-.11,t[-1]))
        y *= 10**(level/20)/rms_peak(y,.1)
    # Soft knee on isolated peaks. No constant saturation.
    y = np.sign(y)*(np.minimum(abs(y),.65)+.26*np.tanh(np.maximum(abs(y)-.65,0)/.26))
    if not np.isfinite(y).all() or max(abs(y))<.02:
        raise ValueError(key)
    path = args.output/key/f"{key}_{v+1:02d}.wav"
    path.parent.mkdir(exist_ok=True,parents=True)
    with wave.open(str(path),"wb") as dst:
        dst.setparams((1,2,rate,0,"NONE","not compressed"))
        dst.writeframes(np.round(y*32767).astype("<i2").tobytes())


def group(prefix, count, start=1):
    return " ".join(f"{prefix}_{j:02d}" for j in range(start,start+count))


cloth = "blanket-movement-2 blanket-movement-3 blanket-movement-4 blanket-movement-5 blanket-movement-6"
breath = "breath-male breath-female2 freakedbreath"
wood = group("bfh1_wood_breaking",4)
gravel = group("bfh1_rock_falling",7)
crack = group("bfh1_rock_breaking",3)
iron = group("bfh1_metal_hit",6)
bell = "gong_01 gong_02 bell_01"
chain = group("bfh1_metal_falling",5)
glass = group("bfh1_glass_breaking",6)
hide = "djembe1 djembe2 djembe3"
drag = "scrape1 scrape2 scrape3"
water = "splash_01 splash_02 tap-water-1"
snap = "click-finger-snap slap2 shouldergrab"
spring = group("spring",7)
rustle = "crumples1 crumples2 pageturn1 pageturn2"

# Each score defines a physical attack, body, and tail. All times in seconds.
# stem tuple = start, source pool, level, playback rate, length, optional lowpass and reverse.
# body tuple = start, frequency, attack, decay, pitch bend, level.
def cue(key, count, length, level, bass, edge, room, body, *stems, plate_gain=0):
    t = timeline(length)
    for v in range(count):
        y = np.zeros_like(t)
        for j,(at,pool,volume,speed,duration,*extra) in enumerate(stems):
            sound = take(pool,v+j,speed,duration,*extra)
            place(y,sound*volume*rand(.92,1.06),at*rand(.94,1.055))
        for at,hz,a,d,bend,vol in body:
            z = resonance(t,hz,a,d*rand(.93,1.07),bend,rand(-.21,.19))
            place(y,vol*z,at*rand(.94,1.06))
        if plate_gain:
            place(y,plate(t,v)*plate_gain,.014)
        if room:
            y = space(y,*room)
        finish(key,v,y,level,bass,edge)


# Deflection. Keep the contact at the projectile, the pressure arrives behind it.
cue("Vortex",5,2.36,-10.8,.848,.009,(.51,.29),
    [(0,48,.047,.30,.44,1.3),(.138,74,.052,.27,-.24,.54)],
    (0,hide,.85,.78,.49),(.014,cloth,.52,.8,.43),(.047,drag,.24,.48,.52,4200,True),
    (.1,iron,.21,.31,.67,2400),(.14,cloth,.39,.59,.64))
# Reflection. A struck plate and a softer return from the same metal.
cue("ReflectionBlock",4,1.29,-11.7,.69,.071,(.22,.13),
    [(0,83,.003,.188,.24,.73)],
    (0,"metal_01 metal_03 metal_04 metal_05",1.0,1.04,.32),
    (.001,"bfh1_metal_hit_06 bfh1_metal_hit_02 bfh1_metal_hit_04",.67,1.12,.145),
    (.002,"metal_07 metal_10 metal_08 metal_09",.54,.87,.37,2100),plate_gain=1.32)
cue("ReflectionMagic",4,1.44,-14.7,.70,.018,(.36,.18),
    [(.06,56,.042,.178,.09,.98),(.08,156,.049,.153,-.05,.41)],
    (.067,"gong_01",.46,.765,.56,2100),(.082,"metal_08 metal_09 metal_07 metal_10",.36,.74,.45,1500),
    (.118,"gong_01",.27,.57,.6,1250),(.086,iron,.18,.64,.21,2200))
cue("Unflinching",4,1.15,-11.9,.79,.046,(.196,.12),
    [(0,64,.006,.139,.23,1)],
    (0,iron,.83,.61,.29),(.008,wood,.54,.64,.19),(.038,hide,.64,.84,.39),
    (.048,drag,.24,.82,.22))
cue("DeathwardBreak",4,2.31,-11.9,.86,.046,(.55,.24),
    [(.018,43,.071,.31,.47,1.24),(.165,68,.03,.282,.12,.64)],
    (0,crack,.75,.8,.61),(.048,glass,.71,.81,.92),(.106,wood,.38,.57,.58),
    (.178,gravel,.6,.74,.85),(.23,glass,.28,1.28,.7))
cue("DeathwardHeal",3,2.41,-15.4,.54,.068,(.61,.36),
    [(.044,91,.19,.46,-.08,.76),(.161,139,.16,.35,-.11,.34)],
    (.02,breath,.6,.88,.44,6100,True),(.085,bell,.46,.46,1.38),(.17,cloth,.35,.63,.83),
    (.25,glass,.2,1.47,.8))
cue("SoulBreak",3,2.13,-14.1,.69,.072,(.58,.29),
    [(.123,83,.08,.304,-.27,.71),(.259,52,.026,.265,.52,1)],
    (0,drag,.33,.89,.257,6800,True),(.129,spring,.5,.7,.48),
    (.234,wood,.87,1.12,.44),(.249,snap,.69,.8,.29),(.288,chain,.47,.77,.801))

# Attacks and short state cues. The pitch of each variant is independent of its timing.
cue("Undodgeable",4,1.34,-13.1,.59,.145,(.23,.19),
    [(0,59,.018,.174,.091,.8),(.053,111,.051,.21,-.17,.54)],
    (0,drag,.61,.91,.392),(.011,iron,.69,.98,.36),(.049,chain,.34,1.27,.37),
    (.084,cloth,.46,1.16,.282,10000,True))
# Preserve the PCG64 stream of the following takes after retiring the four Homing clips.
rng.bit_generator.advance(920914)
cue("Juggernaut",4,1.68,-10.13,.88,.033,(.352,.15),
    [(0,43,.024,.218,.47,1.15),(.081,55,.006,.189,.19,.74)],
    (0,crack,.9,.67,.62),(.038,hide,.57,.55,.4),(.084,gravel,.69,.78,.79),
    (.154,wood,.39,.54,.46))
cue("Chameleon",4,1.32,-15.6,.48,.047,(.197,.15),
    [(.035,86,.058,.16,-.15,.49)],
    (.007,rustle,.55,.85,.3),(.055,cloth,.67,1.17,.29),(.097,chain,.19,.8,.27),
    (.184,drag,.39,.77,.331),(.23,rustle,.18,1.05,.22))
cue("Blamer",3,1.35,-14.7,.73,.039,(.308,.24),
    [(.017,58,.034,.137,.31,.53),(.158,72,.025,.136,.34,.47)],
    (0,breath,.72,.62,.212,5200),(.015,drag,.5,.52,.185),(.152,breath,.74,.52,.39),
    (.172,cloth,.37,.76,.4))
cue("Vampiric",5,1.26,-13.9,.80,.041,(.176,.119),
    [(.043,55,.018,.094,.26,.95),(.17,67,.022,.119,.12,.48)],
    (0,water,.5,.94,.176,7000,True),(.074,"fruit1 fruit2 fruit3",.79,.84,.357),
    (.082,"gulp1 gulp2",.41,.78,.384),(.17,water,.25,.57,.278))
cue("Reaping",4,2.77,-15.2,.51,.112,(.558,.32),
    [(.19,75,.36,.62,-.27,.66),(.81,52,.061,.523,.28,.86)],
    (0,cloth,.27,.67,.83),(.068,breath,.61,.75,1.252,7800,True),
    (.126,bell,.34,.413,1.16,9100,True),(.66,drag,.21,.85,.55),
    (.82,water,.25,1.14,.8),(.93,breath,.48,.74,1.12))
cue("Omen",3,2.63,-13.86,.58,.079,(.73,.43),
    [(0,53,.045,.481,.31,.84),(.11,108,.134,.54,.025,.32)],
    (0,iron,.38,.48,.47),(.02,bell,.83,.53,1.73),(.09,breath,.51,.61,1.09),
    (.13,chain,.23,.53,.93),(.32,glass,.147,.69,.88,8400,True))

# Blink only sounds at the departure. Ignition and the swelling pressure field overlap.
cue("BlinkIgnite",4,1.7,-14.8,.619,.044,(.31,.165),
    [(.023,77,.038,.217,.35,.87)],
    (0,snap,.6,.82,.14),(.022,cloth,.69,.97,.43),(.048,rustle,.57,1.06,.401),
    (.076,glass,.23,1.15,.38))
cue("BlinkStartup",3,2.72,-14.65,.853,.034,(.487,.29),
    [(.032,56,.212,.398,-.31,.98),(.23,44,.061,.39,.46,.83)],
    (0,drag,.45,.51,.48,8000,True),(.021,cloth,.62,.59,.519,9400,True),
    (.224,iron,.31,.43,.784),(.25,water,.43,.58,1.15),(.368,cloth,.35,.66,.736))

cue("NecromancerRise",4,2.122,-12.9,.51,.074,(.477,.24),
    [(0,79,.04,.216,.27,.67),(.147,106,.104,.39,.08,.37)],
    (0,wood,.74,.8,.461),(.075,chain,.45,.91,.68),(.108,breath,.68,.52,.93),
    (.23,crack,.34,.88,.508),(.306,wood,.4,.78,.53))
cue("NecromancerStones",4,1.79,-12.2,.84,.038,(.315,.17),
    [(0,49,.024,.218,.31,.83)],
    (0,crack,.72,.72,.588),(.074,gravel,.7,.75,.83),(.159,gravel,.41,1.11,.783))
cue("VoidConnect",3,2.22,-14.47,.52,.11,(.57,.288),
    [(.028,62,.055,.337,.44,.76),(.12,103,.075,.398,-.2,.49)],
    (0,cloth,.62,.98,.271,12000,True),(.055,drag,.44,.74,.46),(.076,water,.53,.54,.76),
    (.151,bell,.35,.36,1.29),(.167,breath,.63,.58,1.12))
cue("VoidDeparture",3,2.88,-14.15,.65,.074,(.55,.29),
    [(0,91,.039,.188,.3,.58),(.216,54,.069,.365,.39,.73)],
    (0,cloth,.69,.81,.33,11100,True),(.021,drag,.35,.52,.44),
    (.153,spring,.44,.38,.55),(.226,breath,.63,.59,1.19,9300,True),(.33,water,.21,.61,1.09))
cue("VoidArrival",3,2.406,-14.17,.639,.084,(.574,.37),
    [(.101,50,.033,.372,.4,.92),(.212,91,.062,.436,.14,.43)],
    (.023,breath,.58,.86,.31,7200,True),(.106,crack,.53,.83,.68),(.135,water,.57,.81,.76),
    (.19,cloth,.45,.65,1.13),(.322,chain,.28,.57,1.03))
cue("VoidCancel",3,1.19,-13.82,.55,.084,(.167,.113),
    [(0,73,.014,.103,.66,.83)],
    (0,cloth,.71,.95,.21),(.014,wood,.52,1.14,.253),(.052,drag,.59,.65,.33))

# Circular overlap of physical textures over periodic, inharmonic bass. The runtime
# owns the channel pitch and release, so there is no silence or decay at the loop seam.
for key, pools, root, target, edge, depth in (
    ("NecromancerCast", (breath, drag, cloth), 65, .807, .026, -19.2),
    ("VoidLoop", (cloth, water, drag), 54, .919, .002, -17.2),
):
    for v in range(3):
        t = timeline(4)
        bed = np.zeros_like(t)
        for j in range(11):
            pool = pools[j%len(pools)]
            src = take(pool,v+j,rand(.42,.85),1.48,6100 if key=="NecromancerCast" else 1660,j%3==0)
            window = np.sin(np.linspace(0,math.pi,len(src)))**2
            scratch = np.zeros_like(t)
            scratch[:len(src)] = window*src
            bed += np.roll(scratch,samples(j*.36+rand(0,.17))) * (.64 if j%3==0 else .34)
        texture = unit(bed)
        drone = np.zeros_like(t)
        for j,k in enumerate([1,1.021,1.497,2.006,2.98]):
            f = round(4*root*k*rand(.968,1.032))/4
            phase = tau*t*f + .58*np.sin(tau*t*(j+2)/4+rand(0,tau))
            drone += np.sin(phase+rand(0,tau))*(1+.31*np.sin(tau*t*(j+1)/4+rand(0,tau)))/k
        cloud = air(t,root*1.19,.48)
        y = texture*.72+unit(drone)*.62+cloud*.42
        y *= 1+.115*np.cos(tau*t*.5)+.081*np.sin(tau*t*1.25)
        finish(key,v,y,depth,target,edge,loop=True)
print("Baked", len(list(args.output.glob("*/*.wav"))), "mono sound effects at",rate,"Hz")
