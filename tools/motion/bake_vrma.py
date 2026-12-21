"""Makes a VRM animation (.vrma) of the app's own from rotations baked from a tracking recording.

python -I tools/motion/bake_vrma.py <baked.json> <motion.vrma> [--return-seconds 0.8] [--arm-forward 30] [--pieces 0:0.8,2.43:2.77,2.77:3.97x4]
    [--speed 1.25] [--straight-fingers]

The JSON comes from tools/unity/bake-motion.ps1 (avatar detailed design 7.12): per VRM humanoid bone, its place at
rest and a rotation per frame from the reference pose in the avatar root's space, in Unity's axes. The upper body is
kept; the legs are left out, as the camera did not see them, so they stand still under the hips during the motion.
With --return-seconds the motion ends by easing back to its first pose, so a movement cut from a longer recording
ends where it began. With --arm-forward the upper arms lean that many degrees further toward the front while they are
raised, the forearms and hands keeping their directions, so the hands come out in front of the body. With --pieces the
motion is made of stretches of the bake (seconds from its start), one after another, each repeated as many times as
written after an x; where a stretch does not go on from the one before, the movement going on from there fades into
it, so a lull can be skipped. A repeated stretch is bent a little at a time so its end leads straight back into its
start, leaving no join between the repeats. A frame where the hands stop a moment amid a fast movement
(one pose taken twice) is put halfway between its neighbours. With --speed the movement plays that many times as
fast (the return keeps its length). With --straight-fingers every finger keeps the hand's turn, so each one stays
straight as in the reference pose. Uses only the standard library.
"""
import argparse
import json
import math
import os
import struct

FRAMES_PER_SECOND = 30.0

# The VRM 1.0 humanoid's parents (VRMC_vrm humanoid); a bone missing from the bake hangs from its nearest ancestor.
PARENTS = {
    'spine': 'hips', 'chest': 'spine', 'upperChest': 'chest', 'neck': 'upperChest', 'head': 'neck',
    'leftShoulder': 'upperChest', 'leftUpperArm': 'leftShoulder', 'leftLowerArm': 'leftUpperArm', 'leftHand': 'leftLowerArm',
    'rightShoulder': 'upperChest', 'rightUpperArm': 'rightShoulder', 'rightLowerArm': 'rightUpperArm', 'rightHand': 'rightLowerArm',
}
for side in ('left', 'right'):
    for finger, first in (('Thumb', 'Metacarpal'), ('Index', 'Proximal'), ('Middle', 'Proximal'), ('Ring', 'Proximal'), ('Little', 'Proximal')):
        joints = ['Metacarpal', 'Proximal', 'Distal'] if finger == 'Thumb' else ['Proximal', 'Intermediate', 'Distal']
        parent = side + 'Hand'
        for joint in joints:
            name = side + finger + joint
            PARENTS[name] = parent
            parent = name

LEFT_OUT = {'leftUpperLeg', 'leftLowerLeg', 'leftFoot', 'leftToes', 'rightUpperLeg', 'rightLowerLeg', 'rightFoot', 'rightToes'}


def multiply(a, b):
    ax, ay, az, aw = a
    bx, by, bz, bw = b
    return (aw * bx + ax * bw + ay * bz - az * by,
            aw * by - ax * bz + ay * bw + az * bx,
            aw * bz + ax * by - ay * bx + az * bw,
            aw * bw - ax * bx - ay * by - az * bz)


def inverse(q):
    return (-q[0], -q[1], -q[2], q[3])


def normalized(q):
    n = math.sqrt(sum(c * c for c in q)) or 1.0
    return tuple(c / n for c in q)


def slerp(a, b, t):
    dot = sum(x * y for x, y in zip(a, b))
    if dot < 0:
        b = tuple(-c for c in b)
        dot = -dot
    if dot > 0.9995:
        return normalized(tuple(x + ((y - x) * t) for x, y in zip(a, b)))
    theta = math.acos(dot)
    s = math.sin(theta)
    return tuple(((math.sin((1 - t) * theta) * x) + (math.sin(t * theta) * y)) / s for x, y in zip(a, b))


def rotate(q, v):
    x, y, z, w = q
    vx, vy, vz = v
    tx, ty, tz = 2 * (y * vz - z * vy), 2 * (z * vx - x * vz), 2 * (x * vy - y * vx)
    return (vx + w * tx + (y * tz - z * ty), vy + w * ty + (z * tx - x * tz), vz + w * tz + (x * ty - y * tx))


def angle_between(u, v):
    dot = sum(a * b for a, b in zip(u, v)) / ((math.sqrt(sum(a * a for a in u)) * math.sqrt(sum(b * b for b in v))) or 1.0)
    return math.degrees(math.acos(max(-1.0, min(1.0, dot))))


def from_to(u, v):
    """The shortest rotation taking direction u to direction v."""
    cross = (u[1] * v[2] - u[2] * v[1], u[2] * v[0] - u[0] * v[2], u[0] * v[1] - u[1] * v[0])
    dot = sum(a * b for a, b in zip(u, v))
    return normalized((cross[0], cross[1], cross[2], 1.0 + dot))


def smoothstep(edge0, edge1, x):
    t = max(0.0, min(1.0, (x - edge0) / (edge1 - edge0)))
    return t * t * (3 - (2 * t))


# The reference pose's arms point sideways: the avatar's left to -X, its right to +X; its front is +Z (Unity's axes).
ARM_REST = {'leftUpperArm': (-1.0, 0.0, 0.0), 'rightUpperArm': (1.0, 0.0, 0.0)}
FRONT = (0.0, 0.0, 1.0)

# How far an upper arm must have moved from where it starts before it leans forward fully, degrees.
RAISED_FROM = 10.0
RAISED_FULLY = 50.0


def arm_forward(rotations, rest, degrees):
    """
    An upper arm's rotations, each leaned toward the front by up to the given degrees, as far as the arm is raised
    from its first frame, so an arm hanging at rest stays where it is.
    """
    if degrees <= 0 or not rotations:
        return rotations
    start = rotate(rotations[0], rest)
    leaned = []
    for q in rotations:
        direction = rotate(q, rest)
        share = smoothstep(RAISED_FROM, RAISED_FULLY, angle_between(start, direction))
        toward = min(degrees * share, angle_between(direction, FRONT))
        if toward <= 1e-3:
            leaned.append(q)
            continue
        whole = angle_between(direction, FRONT)
        target = slerp_direction(direction, FRONT, toward / whole)
        leaned.append(normalized(multiply(from_to(direction, target), q)))
    return leaned


def slerp_direction(u, v, t):
    theta = math.radians(angle_between(u, v))
    if theta < 1e-6:
        return u
    s = math.sin(theta)
    return tuple(((math.sin((1 - t) * theta) * a) + (math.sin(t * theta) * b)) / s for a, b in zip(u, v))


def to_gltf_rotation(q):
    """Unity (left-handed, the avatar facing +Z) to glTF: the reverse of the app's reader, a reflection through X."""
    return (q[0], -q[1], -q[2], q[3])


def to_gltf_position(p):
    return (-p[0], p[1], p[2])


JOIN_BLEND_SECONDS = 0.2


def parse_pieces(text):
    """The stretches of '0:0.8,1.7:2.07,2.07:3.23x4' as (from, to, times) in seconds."""
    result = []
    for part in text.split(','):
        span, _, times = part.strip().partition('x')
        start, end = span.split(':')
        result.append((float(start), float(end), int(times) if times else 1))
    return result


def joined(before, going_on, after):
    """The frames of both; over the first 0.2 s after, the movement going on from before fades into the one after.

    Fading from the movement keeps the hands moving through the join; holding the last pose made them stop a moment.
    Where the recording has no more frames after before, its last pose is held instead.
    """
    if not before:
        return list(after)
    after = list(after)
    count = min(len(after), int(round(JOIN_BLEND_SECONDS * FRAMES_PER_SECOND)))
    for i in range(count):
        t = (i + 1) / (count + 1)
        source = going_on[i] if i < len(going_on) else before[-1]
        after[i] = slerp(source, after[i], t * t * (3 - (2 * t)))
    return before + after


def closed_loop(rotations, start, end):
    """The frames from start to end, bent a little at a time so the last one leads straight back into the first.

    Where the recording goes on from the end is not quite where the stretch began; that gap is spread evenly over the
    whole stretch, so a repeated stretch has no join to blend: blending a gap at one place bent the swing there.
    """
    stretch = rotations[start:end]
    if not stretch:
        return []
    follow = rotations[end] if end < len(rotations) else stretch[-1]
    gap = multiply(stretch[0], inverse(follow))
    none = (0.0, 0.0, 0.0, 1.0)
    return [normalized(multiply(slerp(none, gap, k / len(stretch)), q)) for k, q in enumerate(stretch)]


def pieces(rotations, spans):
    """The stretches one after another; one going on from where the last ended follows without blending.

    A repeated stretch is closed into a loop, so it goes on from its own end like a stretch that follows.
    """
    result = []
    last_end = None
    for start_seconds, end_seconds, times in spans:
        start = max(0, min(len(rotations), int(round(start_seconds * FRAMES_PER_SECOND))))
        end = max(start, min(len(rotations), int(round(end_seconds * FRAMES_PER_SECOND))))
        stretch = closed_loop(rotations, start, end) if times > 1 else rotations[start:end]
        for _ in range(times):
            if start == last_end:
                result = result + stretch
            else:
                going_on = rotations[last_end:] if last_end is not None else []
                result = joined(result, going_on, stretch)
            # A loop's last frame leads into its start, so what goes on from it is the stretch again.
            last_end = start if times > 1 else end
    return result


STALL_SHARE = 0.35
STALL_MOVING_DEGREES = 8.0


def angle_of(a, b):
    """Degrees of the turn between two rotations."""
    dot = abs(sum(x * y for x, y in zip(a, b)))
    return math.degrees(2 * math.acos(min(1.0, dot)))


def stalls(rotations):
    """Frames that barely move from the one before while the movement goes on fast before and after.

    The bake samples the recording 30 times a second, and where a camera frame came late one pose is taken twice, so
    the hands stop a frame and then jump.
    """
    result = []
    for i in range(2, len(rotations) - 1):
        before = angle_of(rotations[i - 2], rotations[i - 1])
        step = angle_of(rotations[i - 1], rotations[i])
        after = angle_of(rotations[i], rotations[i + 1])
        if after > STALL_MOVING_DEGREES and before > STALL_MOVING_DEGREES and step < STALL_SHARE * min(before, after):
            result.append(i)
    return result


def without_stalls(rotations, frames):
    """The frames, each stalled one put halfway between its neighbours."""
    result = list(rotations)
    for i in frames:
        result[i] = slerp(rotations[i - 1], rotations[i + 1], 0.5)
    return result


FINGERS = ('Thumb', 'Index', 'Middle', 'Ring', 'Little')


def faster(rotations, speed):
    """The frames played that many times as fast, each new frame blended between the two around its time."""
    if math.isclose(speed, 1.0) or len(rotations) < 2:
        return rotations
    if speed <= 0:
        raise ValueError('The speed must be above zero.')
    last = len(rotations) - 1
    result = []
    for i in range(int(math.floor(last / speed)) + 1):
        at = min(last, i * speed)
        below = int(math.floor(at))
        above = min(last, below + 1)
        result.append(slerp(rotations[below], rotations[above], at - below))
    return result


def hand_of_finger(name):
    """The hand a finger bone belongs to, or None for a bone that is not a finger."""
    for finger in FINGERS:
        if finger in name:
            return 'leftHand' if name.startswith('left') else 'rightHand'
    return None


def with_return(rotations, seconds):
    """The frames, then easing from the last pose back to the first over the given seconds."""
    count = int(round(seconds * FRAMES_PER_SECOND))
    if count <= 0 or not rotations:
        return rotations
    first, last = rotations[0], rotations[-1]
    added = []
    for i in range(1, count + 1):
        t = i / count
        eased = t * t * (3 - (2 * t))
        added.append(slerp(last, first, eased))
    return rotations + added


def present_parent(name, bones):
    parent = PARENTS.get(name)
    while parent is not None and parent not in bones:
        parent = PARENTS.get(parent)
    return parent


def build(baked, return_seconds, forward_degrees=0.0, spans=None, speed=1.0, straight_fingers=False):
    bones = {name: bone for name, bone in baked['bones'].items() if name not in LEFT_OUT}
    if 'hips' not in bones:
        raise SystemExit('The bake has no hips.')

    names = ['hips'] + sorted(n for n in bones if n != 'hips')
    index = {name: i for i, name in enumerate(names)}
    frames = None
    world = {}
    timed = {}
    for name in names:
        rotations = [normalized(tuple(q)) for q in bones[name]['rotations']]
        if spans:
            rotations = pieces(rotations, spans)
        timed[name] = rotations
    # A stall is found on the hands, which move most, and smoothed in every bone so the body stays together.
    stalled = sorted({i for hand in ('leftHand', 'rightHand') if hand in timed for i in stalls(timed[hand])})
    for name in names:
        timed[name] = faster(without_stalls(timed[name], stalled), speed)
    for name in names:
        rotations = timed[name]
        # Rotations are from the reference pose in the root's space, so a finger turned as its hand is straight.
        hand = hand_of_finger(name)
        if straight_fingers and hand in timed:
            rotations = timed[hand]
        # The hips hold still: their recorded turn came from the tracking idle, whose movement of the hips is not baked.
        if name == 'hips':
            rotations = [(0.0, 0.0, 0.0, 1.0)] * len(rotations)
        if name in ARM_REST:
            rotations = arm_forward(rotations, ARM_REST[name], forward_degrees)
        world[name] = [to_gltf_rotation(q) for q in with_return(rotations, return_seconds)]
        frames = len(world[name])

    binary = bytearray()
    views, accessors, samplers, channels = [], [], [], []

    def accessor(values, kind, count, minmax=False):
        offset = len(binary)
        binary.extend(struct.pack('<%df' % len(values), *values))
        views.append({'buffer': 0, 'byteOffset': offset, 'byteLength': len(values) * 4})
        entry = {'bufferView': len(views) - 1, 'componentType': 5126, 'count': count, 'type': kind}
        if minmax:
            entry['min'] = [min(values)]
            entry['max'] = [max(values)]
        accessors.append(entry)
        return len(accessors) - 1

    times = accessor([i / FRAMES_PER_SECOND for i in range(frames)], 'SCALAR', frames, minmax=True)
    nodes = []
    for name in names:
        parent = present_parent(name, bones)
        rest = to_gltf_position(bones[name]['rest'])
        if parent is not None:
            above = to_gltf_position(bones[parent]['rest'])
            rest = tuple(a - b for a, b in zip(rest, above))
        node = {'name': name, 'translation': [round(c, 6) for c in rest]}
        children = [index[n] for n in names if present_parent(n, bones) == name]
        if children:
            node['children'] = children
        nodes.append(node)

        local = []
        for f in range(frames):
            q = world[name][f]
            if parent is not None:
                q = multiply(inverse(world[parent][f]), q)
            local.extend(normalized(q))
        output = accessor(local, 'VEC4', frames)
        samplers.append({'input': times, 'output': output, 'interpolation': 'LINEAR'})
        channels.append({'sampler': len(samplers) - 1, 'target': {'node': index[name], 'path': 'rotation'}})

    gltf = {
        'asset': {'version': '2.0', 'generator': 'Virtual Vessel Studio tools/motion/bake_vrma.py'},
        'scene': 0,
        'scenes': [{'nodes': [0]}],
        'nodes': nodes,
        'animations': [{'channels': channels, 'samplers': samplers}],
        'buffers': [{'byteLength': len(binary)}],
        'bufferViews': views,
        'accessors': accessors,
        'extensionsUsed': ['VRMC_vrm_animation'],
        'extensions': {'VRMC_vrm_animation': {
            'specVersion': '1.0',
            'humanoid': {'humanBones': {name: {'node': index[name]} for name in names}},
        }},
    }
    return glb(gltf, bytes(binary))


def glb(gltf, binary):
    text = json.dumps(gltf, separators=(',', ':')).encode('utf-8')
    text += b' ' * ((4 - (len(text) % 4)) % 4)
    binary += b'\0' * ((4 - (len(binary) % 4)) % 4)
    total = 12 + 8 + len(text) + 8 + len(binary)
    return (struct.pack('<III', 0x46546C67, 2, total)
            + struct.pack('<II', len(text), 0x4E4F534A) + text
            + struct.pack('<II', len(binary), 0x004E4942) + binary)


REPOSITORY = os.path.realpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))


def inside_repository(path, extension):
    """The full path of a file with that extension inside the repository; the tool writes the app's own motions there,
    so a path leading elsewhere is refused rather than followed."""
    full = os.path.realpath(path)
    try:
        inside = os.path.commonpath([REPOSITORY, full]) == REPOSITORY
    except ValueError:
        inside = False  # on another drive
    if not inside or os.path.splitext(full)[1].lower() != extension:
        raise SystemExit(f'Expected a {extension} file inside the repository: {path}')
    return full


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument('baked')
    parser.add_argument('output')
    parser.add_argument('--return-seconds', type=float, default=0.0)
    parser.add_argument('--arm-forward', type=float, default=0.0)
    parser.add_argument('--pieces', type=parse_pieces)
    parser.add_argument('--speed', type=float, default=1.0)
    parser.add_argument('--straight-fingers', action='store_true')
    args = parser.parse_args()
    baked_path = inside_repository(args.baked, '.json')
    output_path = inside_repository(args.output, '.vrma')
    with open(baked_path, encoding='utf-8') as f:
        baked = json.load(f)
    if abs(float(baked.get('framesPerSecond', FRAMES_PER_SECOND)) - FRAMES_PER_SECOND) > 1e-6:
        raise SystemExit('The bake must be 30 frames a second.')
    data = build(baked, args.return_seconds, args.arm_forward, args.pieces, args.speed, args.straight_fingers)
    with open(output_path, 'wb') as f:
        f.write(data)
    print(f'{output_path}: {len(data)} bytes')


if __name__ == '__main__':
    main()
