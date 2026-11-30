"""Bakes a set of posed hands into the form DFUVR's hand loader reads (VRUI/HandModel.cs): one GLB per hand,
placed where SteamVR's glove sits so it lines up with the tracked wrist.

    python -I tools/bake_hand.py <style> <source.fbx> <out_dir>

writes <out_dir>/<style>_left.glb and <style>_right.glb, which go in BepInEx/plugins/Hands/.

The source is a binary .fbx with one mesh per hand and pose, named L_/R_ and Open_Hand, Closed_Fist,
Pointing_Hand, Thumbs_Up, Grabbing_Hand (Kickin It Studios' Low Poly Hands), each with the fingers along -Z,
the thumb up (+Y) and the wrist at its origin. The mod shows the pose that matches the controller's buttons
(VRUI/HandSkeleton.cs).

SteamVR's glove is read from the local SteamVR install for its skeleton only (where the hand sits);
nothing of it is written. The source models keep their own licence: Kickin It Studios' pack may not be
re-sold or shared as 3D models, so never commit or ship the baked files.
"""
import json, math, os, re, struct, sys, zlib

GLOVE = os.path.join(os.environ.get('STEAMVR', r'C:\Program Files (x86)\Steam\steamapps\common\SteamVR'),
                     'resources', 'rendermodels', 'vr_glove', 'vr_glove_%s_model_slim.glb')

# ---- small vector / matrix helpers (lists, row-major 4x4) ----
def sub(a, b): return tuple(x - y for x, y in zip(a, b))
def add(a, b): return tuple(x + y for x, y in zip(a, b))
def scl(a, s): return tuple(x * s for x in a)
def dot(a, b): return sum(x * y for x, y in zip(a, b))
def cross(a, b): return (a[1]*b[2]-a[2]*b[1], a[2]*b[0]-a[0]*b[2], a[0]*b[1]-a[1]*b[0])
def length(a): return math.sqrt(dot(a, a))
def norm(a): l = length(a); return scl(a, 1 / l) if l > 0 else a
def mul(A, B): return [[sum(A[i][k] * B[k][j] for k in range(4)) for j in range(4)] for i in range(4)]
def rot3(R, p): return tuple(sum(R[r][c] * p[c] for c in range(3)) for r in range(3))
def qmat(x, y, z, w):
    return [[1-2*(y*y+z*z), 2*(x*y-z*w), 2*(x*z+y*w)], [2*(x*y+z*w), 1-2*(x*x+z*z), 2*(y*z-x*w)], [2*(x*z-y*w), 2*(y*z+x*w), 1-2*(x*x+y*y)]]
def rigid(R, t): return [[R[r][0], R[r][1], R[r][2], t[r]] for r in range(3)] + [[0, 0, 0, 1]]
def rigid_inverse(M):
    R = [[M[c][r] for c in range(3)] for r in range(3)]
    t = rot3(R, (M[0][3], M[1][3], M[2][3]))
    return rigid(R, scl(t, -1))
# ---- glTF reading ----
def load_glb(path):
    b = open(path, 'rb').read()
    jl = struct.unpack_from('<I', b, 12)[0]
    return json.loads(b[20:20 + jl]), b, 20 + jl + 8

def accessor(doc, b, bs, ai):
    a = doc['accessors'][ai]; v = doc['bufferViews'][a['bufferView']]
    n = {'SCALAR': 1, 'VEC2': 2, 'VEC3': 3, 'VEC4': 4, 'MAT4': 16}[a['type']]
    f, size = {5126: ('f', 4), 5125: ('I', 4), 5123: ('H', 2), 5121: ('B', 1)}[a['componentType']]
    off = bs + v.get('byteOffset', 0) + a.get('byteOffset', 0)
    stride = v.get('byteStride', size * n)
    out = [struct.unpack_from('<' + f * n, b, off + i * stride) for i in range(a['count'])]
    if a.get('normalized') and f != 'f':
        top = {'H': 65535.0, 'B': 255.0}[f]; out = [tuple(x / top for x in t) for t in out]
    return out

def node_matrix(n):
    if 'matrix' in n:
        m = n['matrix']; return [[m[c * 4 + r] for c in range(4)] for r in range(4)]
    R = qmat(*n.get('rotation', [0, 0, 0, 1])); t = n.get('translation', [0, 0, 0]); s = n.get('scale', [1, 1, 1])
    return [[R[r][0]*s[0], R[r][1]*s[1], R[r][2]*s[2], t[r]] for r in range(3)] + [[0, 0, 0, 1]]

def world_matrices(doc):
    nodes = doc['nodes']; parent = {}
    for i, n in enumerate(nodes):
        for c in n.get('children', []): parent[c] = i
    cache = {}
    def world(i):
        if i not in cache:
            cache[i] = mul(world(parent[i]), node_matrix(nodes[i])) if i in parent else node_matrix(nodes[i])
        return cache[i]
    return [world(i) for i in range(len(nodes))]

def glove_skeleton(side):
    doc, b, bs = load_glb(GLOVE % side)
    W = world_matrices(doc)
    joints = doc['skins'][0]['joints']
    frames = [W[k] for k in joints]                      # bind pose of each of the 31 bones
    inverse_binds = accessor(doc, b, bs, doc['skins'][0]['inverseBindMatrices'])
    return frames, [tuple(f[r][3] for r in range(3)) for f in frames], inverse_binds

# ---- fitting ----
def quaternion(R):
    """(x, y, z, w) of a rotation matrix."""
    t = R[0][0] + R[1][1] + R[2][2]
    if t > 0:
        s = math.sqrt(t + 1) * 2
        return ((R[2][1] - R[1][2]) / s, (R[0][2] - R[2][0]) / s, (R[1][0] - R[0][1]) / s, s / 4)
    if R[0][0] > R[1][1] and R[0][0] > R[2][2]:
        s = math.sqrt(1 + R[0][0] - R[1][1] - R[2][2]) * 2
        return (s / 4, (R[0][1] + R[1][0]) / s, (R[0][2] + R[2][0]) / s, (R[2][1] - R[1][2]) / s)
    if R[1][1] > R[2][2]:
        s = math.sqrt(1 + R[1][1] - R[0][0] - R[2][2]) * 2
        return ((R[0][1] + R[1][0]) / s, s / 4, (R[1][2] + R[2][1]) / s, (R[0][2] - R[2][0]) / s)
    s = math.sqrt(1 + R[2][2] - R[0][0] - R[1][1]) * 2
    return ((R[0][2] + R[2][0]) / s, (R[1][2] + R[2][1]) / s, s / 4, (R[1][0] - R[0][1]) / s)

# ---- posed hand sets (binary FBX) ----
POSE_NAMES = {'Open_Hand': 'open', 'Closed_Fist': 'fist', 'Pointing_Hand': 'point', 'Thumbs_Up': 'thumbsup', 'Grabbing_Hand': 'grab'}

def read_fbx(path):
    """{model name: (vertices, triangles)} from a binary FBX, each mesh with its model's transform applied."""
    data = open(path, 'rb').read()
    if data[:20] != b'Kaydara FBX Binary  ':
        sys.exit('%s is not a binary FBX' % path)
    wide = struct.unpack_from('<I', data, 23)[0] >= 7500
    def prop(at):
        t = chr(data[at]); at += 1
        simple = {'Y': ('<h', 2), 'C': ('<B', 1), 'I': ('<i', 4), 'F': ('<f', 4), 'D': ('<d', 8), 'L': ('<q', 8)}
        if t in simple:
            fmt, n = simple[t]; return struct.unpack_from(fmt, data, at)[0], at + n
        if t in 'fdlib':
            n, enc, clen = struct.unpack_from('<III', data, at); at += 12
            raw = data[at:at + clen]; at += clen
            if enc == 1: raw = zlib.decompress(raw)
            fmt = {'f': 'f', 'd': 'd', 'l': 'q', 'i': 'i', 'b': 'B'}[t]
            return list(struct.unpack('<%d%s' % (n, fmt), raw[:n * struct.calcsize(fmt)])), at
        if t in 'SR':
            n = struct.unpack_from('<I', data, at)[0]; at += 4
            return (data[at:at + n].decode('utf-8', 'replace') if t == 'S' else data[at:at + n]), at + n
        raise ValueError('FBX property type %r' % t)
    def node(at):
        end, nprops, _ = struct.unpack_from('<QQQ' if wide else '<III', data, at); at += 24 if wide else 12
        if end == 0: return None, at
        name = data[at + 1:at + 1 + data[at]].decode('ascii', 'replace'); at += 1 + data[at]
        props = []
        for _ in range(nprops):
            v, at = prop(at); props.append(v)
        children = []
        while at < end - (25 if wide else 13):
            c, at = node(at)
            if c is None: break
            children.append(c)
        return (name, props, children), end
    top, at = [], 27
    while at < len(data):
        n, at = node(at)
        if n is None: break
        top.append(n)
    child = lambda n, name: [c for c in n[2] if c[0] == name]
    objects = child(('', [], top), 'Objects')[0]
    geometries = {c[1][0]: c for c in objects[2] if c[0] == 'Geometry'}
    models = {c[1][0]: c for c in objects[2] if c[0] == 'Model'}
    out = {}
    for link in child(('', [], top), 'Connections')[0][2]:
        g, m = geometries.get(link[1][1]), models.get(link[1][2])
        if g is None or m is None: continue
        V = child(g, 'Vertices')[0][1][0]; P = child(g, 'PolygonVertexIndex')[0][1][0]
        p70 = {pp[1][0]: pp[1][4:] for pp in child(m, 'Properties70')[0][2]}
        rx, ry, rz = (math.radians(a) for a in p70.get('Lcl Rotation', [0, 0, 0]))
        sx, sy, sz = p70.get('Lcl Scaling', [1, 1, 1]); tx, ty, tz = p70.get('Lcl Translation', [0, 0, 0])
        def place(x, y, z):
            x, y, z = x * sx, y * sy, z * sz
            y, z = y * math.cos(rx) - z * math.sin(rx), y * math.sin(rx) + z * math.cos(rx)   # FBX Euler XYZ
            x, z = x * math.cos(ry) + z * math.sin(ry), -x * math.sin(ry) + z * math.cos(ry)
            x, y = x * math.cos(rz) - y * math.sin(rz), x * math.sin(rz) + y * math.cos(rz)
            return (x + tx, y + ty, z + tz)
        verts = [place(*V[i:i + 3]) for i in range(0, len(V), 3)]
        tris, poly = [], []
        for i in P:
            poly.append(~i if i < 0 else i)
            if i < 0:
                tris += [(poly[0], poly[k], poly[k + 1]) for k in range(1, len(poly) - 1)]; poly = []
        out[m[1][1].split('\x00')[0]] = (verts, tris)
    return out

def bake_poses(path, side):
    """Each pose of one hand, placed by its open hand onto SteamVR's glove: the wrist on the glove's wrist,
    the fingers along the glove's, the thumb on its side, scaled to the glove's length."""
    meshes = read_fbx(path)
    frames, pos, _ = glove_skeleton(side)
    # The glove's frame (as HandPoser's): across the knuckles from the index, forward along the hand, and
    # the palm: the side its relaxed fingers and thumb curl towards
    across = norm(sub(pos[7], pos[22]))
    forward = norm(sub(sub(pos[12], pos[1]), scl(across, dot(sub(pos[12], pos[1]), across))))
    normal = norm(cross(forward, across))
    curl = sum(dot(sub(pos[tip], pos[base]), normal) for base, tip in ((2, 5), (7, 10), (12, 15), (17, 20), (22, 25)))
    palm = scl(normal, 1 if curl > 0 else -1)
    # The source's: fingers along -Z, the index above the little finger (thumb up, so index-to-little is
    # -Y and the glove's across, little-to-index, is +Y), palm to -X on a right hand (+X on a left). SteamVR's
    # gloves are mirrored in file space, so the source hand is the one whose palm is on the same side of
    # forward x across as the glove's: the placement is then a plain rotation, not a mirror image.
    use_right = curl < 0
    prefix = 'R_' if use_right else 'L_'
    found = {POSE_NAMES[n[2:]]: meshes[n] for n in meshes if n.startswith(prefix) and n[2:] in POSE_NAMES}
    if 'open' not in found:
        sys.exit('%s has no %sOpen_Hand' % (path, prefix))
    src = ((0, 0, -1), (0, 1, 0), (-1 if use_right else 1, 0, 0))
    dst = (forward, across, palm)
    R = [[sum(dst[k][r] * src[k][c] for k in range(3)) for c in range(3)] for r in range(3)]
    V, _ = found['open']
    reach = max(-v[2] for v in V)
    scale = dot(sub(pos[15], pos[1]), forward) / reach
    # Sideways, the palm's middle (between the knuckles and the wrist) goes on the glove's knuckle line
    palm_part = [v for v in V if 0.3 * reach < -v[2] < 0.5 * reach]
    middle = tuple((min(v[k] for v in palm_part) + max(v[k] for v in palm_part)) / 2 for k in range(3))
    knuckles = scl(add(add(pos[7], pos[12]), add(pos[17], pos[22])), 0.25)
    placed = add(pos[1], rot3(R, scl(middle, scale)))
    shift = sub(knuckles, placed)
    shift = sub(shift, scl(forward, dot(shift, forward)))
    offset = add(pos[1], shift)
    G = frames[1]
    anchor = {'translation': [G[r][3] for r in range(3)], 'rotation': list(quaternion([row[:3] for row in G[:3]]))}
    poses, out = [], []
    for name in ('open', 'fist', 'point', 'thumbsup', 'grab'):
        if name not in found: continue
        V, T = found[name]
        P = [add(offset, rot3(R, scl(v, scale))) for v in V]
        # Faces outward (the source's winding is kept unless the mesh comes out inside out)
        volume = sum(dot(P[a], cross(P[b], P[c])) for a, b, c in T)
        if volume < 0: T = [(a, c, b) for a, b, c in T]
        # The glove texture is a dither: any even spread of UVs will do
        vertices = [(p, (dot(p, across) / 0.1, dot(p, forward) / 0.1), {0: 1.0}) for p in P]
        poses.append(name); out.append((vertices, T))
    node = {'name': 'Wrist', 'translation': anchor['translation'], 'rotation': anchor['rotation'], 'parent': None}
    rig = {'poses': poses, 'anchor': anchor}
    # The pointing index finger's tip (the furthest point along the hand), which pokes the menus
    pointing = out[poses.index('point') if 'point' in poses else 0][0]
    rig['tip'] = list(max((v[0] for v in pointing), key=lambda p: dot(p, forward)))
    return out, [rigid_inverse(G)], [node], rig

# ---- writing ----
def write_glb(path, meshes, inverse_binds, nodes, rig, title):
    """meshes: [(vertices, triangles)], each a mesh skinned to the same skeleton (the first is shown)."""
    blob = bytearray(); views = []; accessors = []
    def put(fmt, rows, ctype, typ, target=None, minmax=False):
        while len(blob) % 4: blob.append(0)
        start = len(blob)
        for r in rows: blob.extend(struct.pack('<' + fmt, *r))
        views.append({'buffer': 0, 'byteOffset': start, 'byteLength': len(blob) - start, **({'target': target} if target else {})})
        a = {'bufferView': len(views) - 1, 'componentType': ctype, 'count': len(rows), 'type': typ}
        if minmax:
            a['min'] = [min(r[k] for r in rows) for k in range(3)]; a['max'] = [max(r[k] for r in rows) for k in range(3)]
        accessors.append(a); return len(accessors) - 1
    primitives = []
    for vertices, tris in meshes:
        joints, weights = [], []
        for _, _, bones in vertices:
            top = sorted(bones.items(), key=lambda kv: -kv[1])[:4]
            total = sum(w for _, w in top) or 1.0
            top += [(0, 0.0)] * (4 - len(top))
            joints.append(tuple(k for k, _ in top)); weights.append(tuple(w / total for _, w in top))
        pos = put('3f', [v[0] for v in vertices], 5126, 'VEC3', 34962, True)
        uv = put('2f', [v[1] for v in vertices], 5126, 'VEC2', 34962)
        jt = put('4H', joints, 5123, 'VEC4', 34962)
        wt = put('4f', weights, 5126, 'VEC4', 34962)
        ix = put('I', [(i,) for t in tris for i in t], 5125, 'SCALAR', 34963)
        primitives.append({'attributes': {'POSITION': pos, 'TEXCOORD_0': uv, 'JOINTS_0': jt, 'WEIGHTS_0': wt}, 'indices': ix})
    ib = put('16f', [tuple(m[r][c] for c in range(4) for r in range(4)) for m in inverse_binds], 5126, 'MAT4')
    n = len(nodes)
    out = [{'name': nd['name'], 'translation': nd['translation'], 'rotation': nd['rotation']} for nd in nodes]
    for i, nd in enumerate(nodes):
        if nd['parent'] is not None:
            out[nd['parent']].setdefault('children', []).append(i)
    out.append({'name': 'Hand mesh', 'mesh': 0, 'skin': 0})
    roots = [i for i, nd in enumerate(nodes) if nd['parent'] is None] + [n]
    doc = {
        'asset': {'version': '2.0', 'generator': 'DFUVR tools/bake_hand.py', 'extras': {'title': title, 'dfuvr': rig}},
        'scene': 0, 'scenes': [{'nodes': roots}],
        'nodes': out,
        'meshes': [{'primitives': [p]} for p in primitives],
        'skins': [{'joints': list(range(n)), 'inverseBindMatrices': ib}],
        'accessors': accessors, 'bufferViews': views, 'buffers': [{'byteLength': len(blob)}],
    }
    js = json.dumps(doc, separators=(',', ':')).encode()
    js += b' ' * (-len(js) % 4)
    while len(blob) % 4: blob.append(0)
    total = 12 + 8 + len(js) + 8 + len(blob)
    with open(path, 'wb') as f:
        f.write(struct.pack('<III', 0x46546C67, 2, total))
        f.write(struct.pack('<II', len(js), 0x4E4F534A)); f.write(js)
        f.write(struct.pack('<II', len(blob), 0x004E4942)); f.write(blob)

def main():
    if len(sys.argv) != 4 or not sys.argv[2].lower().endswith('.fbx'):
        sys.exit(__doc__)
    style, source, out = sys.argv[1], sys.argv[2], sys.argv[3]
    os.makedirs(out, exist_ok=True)
    for side in ('left', 'right'):
        meshes, inverse_binds, nodes, rig = bake_poses(source, side)
        path = os.path.join(out, '%s_%s.glb' % (style, side))
        write_glb(path, meshes, inverse_binds, nodes, rig, {})
        print('%s: poses %s, %d triangles' % (path, ', '.join(rig['poses']), sum(len(t) for _, t in meshes)))

if __name__ == '__main__':
    main()
