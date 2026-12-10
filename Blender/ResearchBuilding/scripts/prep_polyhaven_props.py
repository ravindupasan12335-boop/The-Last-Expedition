# Builds Unity texture sets for the Poly Haven facility props (tables, tube lights, machines) and merges
# their materials + placements into Assets/Building/FacilityProps/props_manifest.json.
# Source: G:\Gmora-game Assets\facility\polyhaven (2K glTF downloads, CC0). Meshes come from build_polyhaven_props.py.
# Run with system Python (Pillow + numpy). Safe to re-run: it replaces its own manifest entries.
import json, os, shutil
import numpy as np
from PIL import Image

SRC = r"G:\Gmora-game Assets\facility\polyhaven"
DST = r"G:\G_Mora\The Last Expedition\Assets\Building\FacilityProps"
UNITY_ROOT = "Assets/Building/FacilityProps"

# (unity material, fbx material, poly haven asset, emission texture or None, extra settings)
MATS = [
    ('M_MetalDesk', 'metal_office_desk', 'metal_office_desk', None, {}),
    ('M_WoodenCabinet', 'WoodenTable_03', 'WoodenTable_03', None, {}),
    ('M_ToolCart', 'tool_cart', 'tool_cart', None, {}),
    ('M_MetalRack', 'worn_metal_rack', 'worn_metal_rack', None, {}),
    ('M_DrillPress', 'old_drill_press', 'old_drill_press', None, {}),
    ('M_Compressor', 'old_military_compressor', 'old_military_compressor', None, {}),
    ('M_CompressorGlass', 'old_military_compressor_glass', 'old_military_compressor', None, {'transparent': True, 'color': [1, 1, 1, 0.3]}),
    ('M_ControlPanel', 'vintage_spacecraft_instrument', 'vintage_spacecraft_instrument', None, {}),
    ('M_ControlPanelGlass', 'vintage_spacecraft_instrument_glass', 'vintage_spacecraft_instrument', None, {'transparent': True, 'color': [1, 1, 1, 0.3]}),
    ('M_PowerBox', 'power_box_01', 'power_box_01', None, {}),
    ('M_TubeLightCaged', 'caged_hanging_light', 'caged_hanging_light', 'caged_hanging_light_emissive_2k.jpg', {'emissionIntensity': 3.0}),
    ('M_TubeLightCaged_Off', 'caged_hanging_light_off', 'caged_hanging_light', None, {}),
    ('M_TubeBatten', 'mounted_fluorescent_lights', 'mounted_fluorescent_lights', None, {}),
    ('M_TubeBattenGlass', 'mounted_fluorescent_lights_glass', 'mounted_fluorescent_lights', 'mounted_fluorescent_lights_emission_2k.jpg', {'emissionIntensity': 3.0}),
    ('M_TubeBattenGlass_Off', 'mounted_fluorescent_lights_glass_off', 'mounted_fluorescent_lights', None, {}),
    ('M_IndustrialLamp', 'hanging_industrial_lamp', 'hanging_industrial_lamp', 'hanging_industrial_lamp_emissive_2k.jpg', {'emissionIntensity': 4.0}),
    ('M_IndustrialLamp_Off', 'hanging_industrial_lamp_off', 'hanging_industrial_lamp', None, {}),
    ('M_LampGlass', 'hanging_industrial_lamp_glass', None, None, {'transparent': True, 'color': [0.8, 0.8, 0.8, 0.2],
                                                                   'normal': 'hanging_industrial_lamp_glass_nor_gl_2k.jpg', 'smoothness': 0.9}),
]

# placement in Unity world space. Ground floor y 0.6 (ceiling 3.45), first floor y 3.6 (ceiling 7.0); front door faces +Z.
# anchor "top" = the target is the top-centre of the bounds (ceiling lights). light = [range, intensity, flicker 0/1]
P = []
def put(name, pos, yaw=0, anchor='', light=None):
    P.append({'fbx': f"{UNITY_ROOT}/Models/{name}.fbx", 'name': name, 'position': list(pos), 'yaw': yaw, 'pitch': 0.0,
              'scale': 1.0, 'anchor': anchor, 'light': light or []})

# old tables / furniture
put('SM_MetalDesk', (-7.9, 0.6, -3.58))
put('SM_DeskDrawer', (-6.75, 0.6, -2.35), 28)
put('SM_ControlPanel_Broken', (-8.35, 1.39, -3.75), 8)
put('SM_WoodenCabinet', (-9.32, 0.6, 2.3), 90)
put('SM_ToolCart', (-3.1, 0.6, 1.9), 15)
put('SM_MetalRack', (3.6, 0.6, -3.93))
put('SM_ControlPanel', (-7.55, 1.52, 0.35), 180)
# broken machines
put('SM_DrillPress', (9.2, 0.6, 0.95), -90)
put('SM_Compressor_Broken', (9.15, 0.6, 2.95))
put('SM_PowerBox_Open', (2.4, 1.45, -3.95))
# ground-floor ceiling lights (two flicker, the rest dead / broken)
put('SM_TubeLight_Hanging', (6.5, 3.45, 0.4), 0, 'top', [7.0, 1.6, 1])
put('SM_TubeLight_Hanging_Broken', (3.4, 3.45, 0.4), 0, 'top')
put('SM_TubeLight_Hanging', (-7.3, 3.45, 0.4), 0, 'top')
put('SM_TubeLight_Hanging_Broken', (-3.2, 3.45, -1.6), 160, 'top')
put('SM_IndustrialLamp', (7.8, 3.45, -2.6), 0, 'top', [6.0, 2.0, 1])
put('SM_IndustrialLamp_Broken', (0.0, 3.45, -1.2), 0, 'top')
put('SM_IndustrialLamp_Broken', (-0.4, 3.45, 2.6), 0, 'top')
# first-floor ceiling battens
put('SM_TubeLight_Batten', (-7.0, 7.0, 0.0), 0, 'top')
put('SM_TubeLight_Batten_Broken', (-2.0, 7.0, 1.5), 0, 'top')
put('SM_TubeLight_Batten_Broken', (3.0, 7.0, -0.5), 0, 'top')
put('SM_TubeLight_Batten', (7.5, 7.0, 0.5), 0, 'top')
put('SM_IndustrialLamp_Broken', (0.5, 7.0, -1.5), 0, 'top')


def tex_path(asset, kind):
    return os.path.join(SRC, asset, 'textures', f'{asset}_{kind}_2k.jpg')


def main():
    tex_root = os.path.join(DST, 'Textures')
    made = {}  # asset -> dict of unity paths (shared by on/off/glass variants)
    entries = []
    for uname, src, asset, emis, extra in MATS:
        e = {'name': uname, 'src': src, 'baseColor': '', 'normal': '', 'metallicSmoothness': '', 'occlusion': '',
             'emission': '', 'transparent': bool(extra.get('transparent')), 'color': extra.get('color', [1, 1, 1, 1]),
             'emissionIntensity': extra.get('emissionIntensity', 1.0), 'smoothness': extra.get('smoothness', 1.0)}
        if asset and asset not in made:
            tag = ''.join(w.capitalize() for w in asset.split('_'))
            d = os.path.join(tex_root, 'PH_' + tag); os.makedirs(d, exist_ok=True)
            rel = lambda f: f"{UNITY_ROOT}/Textures/PH_{tag}/{f}"
            shutil.copy(tex_path(asset, 'diff'), os.path.join(d, f'T_{tag}_BaseColor.jpg'))
            shutil.copy(tex_path(asset, 'nor_gl'), os.path.join(d, f'T_{tag}_Normal.jpg'))
            arm = np.asarray(Image.open(tex_path(asset, 'arm')).convert('RGB'), dtype=np.float32) / 255.0
            ao, rough, metal = arm[..., 0], arm[..., 1], arm[..., 2]
            ms = np.stack([metal, metal, metal, 1.0 - rough], -1)
            Image.fromarray((np.clip(ms, 0, 1) * 255 + 0.5).astype(np.uint8), 'RGBA').save(os.path.join(d, f'T_{tag}_MetallicSmoothness.png'))
            Image.fromarray((np.clip(ao, 0, 1) * 255 + 0.5).astype(np.uint8), 'L').save(os.path.join(d, f'T_{tag}_AO.png'))
            made[asset] = {'dir': d, 'rel': rel, 'tag': tag,
                           'baseColor': rel(f'T_{tag}_BaseColor.jpg'), 'normal': rel(f'T_{tag}_Normal.jpg'),
                           'metallicSmoothness': rel(f'T_{tag}_MetallicSmoothness.png'), 'occlusion': rel(f'T_{tag}_AO.png')}
        if asset:
            m = made[asset]
            for k in ('baseColor', 'normal', 'metallicSmoothness', 'occlusion'):
                e[k] = m[k]
            if emis:
                shutil.copy(os.path.join(SRC, asset, 'textures', emis), os.path.join(m['dir'], f"T_{m['tag']}_Emission.jpg"))
                e['emission'] = m['rel'](f"T_{m['tag']}_Emission.jpg")
        if extra.get('normal'):
            d = os.path.join(tex_root, 'PH_LampGlass'); os.makedirs(d, exist_ok=True)
            shutil.copy(os.path.join(SRC, 'hanging_industrial_lamp', 'textures', extra['normal']), os.path.join(d, 'T_LampGlass_Normal.jpg'))
            e['normal'] = f"{UNITY_ROOT}/Textures/PH_LampGlass/T_LampGlass_Normal.jpg"
        entries.append(e)
        print('ok', uname)

    path = os.path.join(DST, 'props_manifest.json')
    with open(path) as f:
        man = json.load(f)
    names = {e['name'] for e in entries}
    fbx = {p['fbx'] for p in P}
    man['materials'] = [m for m in man['materials'] if m['name'] not in names] + entries
    man['models'] = [m for m in man['models'] if m['fbx'] not in fbx] + P
    with open(path, 'w') as f:
        json.dump(man, f, indent=1)
    print(len(man['materials']), 'materials,', len(man['models']), 'models')


if __name__ == '__main__':
    main()
