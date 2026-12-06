# Builds Unity-ready texture sets for the facility props and writes props_manifest.json.
# Source: G:\Gmora-game Assets\facility. Run with system Python (needs Pillow + numpy).
import json, os, shutil
import numpy as np
from PIL import Image

SRC = r"G:\Gmora-game Assets\facility"
RT = SRC + r"\militaryradio\MilitaryRadio\T_Textures"
TB = SRC + r"\Textures_6\textures"
DST = r"G:\G_Mora\The Last Expedition\Assets\Building\FacilityProps"
UNITY_ROOT = "Assets/Building/FacilityProps"


def arr(p):
    return np.asarray(Image.open(p).convert('RGB'), dtype=np.float32) / 255.0


def gray(p):
    return np.asarray(Image.open(p).convert('L'), dtype=np.float32) / 255.0


MATS = []  # (unity name, fbx material name, dict)
def radio(name, src, d, base, normal, orm, emis=None):
    MATS.append((name, src, dict(base=os.path.join(RT, d, base), normal=os.path.join(RT, d, normal),
                                 orm=os.path.join(RT, d, orm), emis=os.path.join(RT, d, emis) if emis else None)))

radio('M_Ampfilter_First', 'Ampfilter_First', 'T_Ampfilter', 'T_Ampfilter_BaseColor_1.png', 'T_Ampfilter_Normal_1.png', 'T_Ampfilter_ORM_1.png')
radio('M_Ampfilter_Second', 'Ampfilter_Second', 'T_Ampfilter', 'T_Ampfilter_BaseColor_2.png', 'T_Ampfilter_Normal_2.png', 'T_Ampfilter_ORM_2.png')
radio('M_HandRadio', 'HandRadio', 'HandRadio', 'T_HandRadio_BaseColor.png', 'T_HandRadio_Normal.png', 'T_HandRadio_ORM.png')
radio('M_Headphones', 'Headphones', 'HeadPhone', 'T_Headphones_BaseColor.png', 'T_Headphones_Normal.png', 'T_Headphone_ORM.png')
radio('M_HeadphonesHolder', 'HeadphoneHolder', 'HeadPhonesHolder', 'T_HeadphonesHolder_BaseColor.png', 'T_HeadphonesHolder_Normal.png', 'T_HeadphoneHolder_ORM.png')
radio('M_RadioCorpus', 'Corpus_high', 'T_Radio', 'T_Radio_BaseColor_1.png', 'T_Radio_Normal_1.png', 'T_Radio_ORM_1.png')
radio('M_Radio', 'Radio_2', 'T_Radio', 'T_Radio_BaseColor_2.png', 'T_Radio_Normal_2.png', 'T_Radio_ORM_2.png', 'RadioTexturing_Radio_2_Emissive.png')
radio('M_Telephone', 'Telephone', 'Telephone', 'T_Telephone_BaseColor.png', 'T_Telephone_Normal.png.png', 'T_Telephone_ORM.png')
radio('M_WalkieTalkie', 'WalkieTalkie', 'T_WalkieTalkie', 'T_WalkieTalkie_BaseColor.png', 'T_WalkieTalkie_Normal.png', 'T_WalkieTalkie_ORM.png', 'T_WalkeTalkie_Emissieve.png')
for shape in ('Barrel', 'Barrel_cut', 'Barrel_stiffener'):
    stem = shape.lower()
    for var in ('biohazard', 'flammable', 'toxic'):
        d = os.path.join(TB, shape, var)
        p = lambda s: os.path.join(d, f'{stem}_default_{s}.png')
        MATS.append((f'M_{shape}_{var}', f'M_{shape}_{var}', dict(base=p('BaseColor'), normal=p('Normal'), rough=p('Roughness'), metal=p('Metallic'))))
c = SRC + r"\Textures_6\Canister_"
MATS.append(('M_Canister', 'M_Canister', dict(base=c + 'Base_color.png', normal=c + 'Normal.png', rough=c + 'Roughness.png', metal=c + 'Metallic.png', ao=c + 'Mixed_AO.png')))
pc = SRC + r"\power_cable_vgyiea1aw_mid\Power_Cable_vgyiea1aw_Mid_2K_"
MATS.append(('M_PowerCable', 'M_PowerCable', dict(base=pc + 'BaseColor.jpg', normal=pc + 'Normal.jpg', rough=pc + 'Roughness.jpg', ao=pc + 'AO.jpg')))
cr = SRC + r"\wooden-crate-low-poly-pbr\textures\Crate_"
MATS.append(('M_Crate', 'M_Crate', dict(base=cr + 'Albedo.png', normal=cr + 'Normal.png', rough=cr + 'Roughness.png', metal=cr + 'Metalness.png', ao=cr + 'AO.png')))
dm = SRC + r"\tex\png\DefaultMaterial_"
MATS.append(('M_Generator', 'M_LowFin', dict(base=dm + 'Base_Color_1001.png', normal=dm + 'Normal_OpenGL_1001.png', rough=dm + 'Roughness_1001.png', metal=dm + 'Metallic_1001.png', ao=dm + 'Mixed_AO_1001.png')))

# placement in Unity world space (x, y = floor height, z), yaw in degrees
PLACE = [
    ('SM_Radio', (6.0, 1.52, 0.40), 180), ('SM_Ampfilter', (7.15, 1.52, 0.40), 180), ('SM_Telephone', (5.55, 1.52, 0.45), 160),
    ('SM_Headphones', (6.6, 1.52, 0.55), 200), ('SM_HeadphonesHolder', (2.45, 1.52, 0.40), 180),
    ('SM_HandRadio', (2.95, 1.52, 0.40), 180), ('SM_WalkieTalkie_empty', (3.45, 1.52, 0.35), 170), ('SM_WailkieTalkieHolder', (3.95, 1.52, 0.45), 180),
    ('SM_RadioBattery', (3.0, 1.52, 0.68), 90), ('SM_WalkieTalkie_battery', (3.55, 1.52, 0.68), 30), ('SM_WalkieTalkie_GPS', (3.85, 1.52, 0.70), 0),
    ('SM_WalkieTalkie_LongAntenna', (4.25, 1.52, 0.60), 0), ('SM_WalkieTalkie_ShortAntenna', (4.35, 1.52, 0.35), 0),
    ('SM_Generator', (5.5, 0.6, -2.5), 90), ('SM_PowerCable', (4.5, 0.6, -2.2), 0),
    ('SM_Crate', (8.5, 0.6, -3.3), 0), ('SM_Crate', (8.5, 1.32, -3.3), 12), ('SM_Crate', (7.65, 0.6, -3.45), -15),
    ('SM_Barrel', (4.2, 0.0, 7.0), 0), ('SM_BarrelCut', (3.45, 0.0, 7.75), 35), ('SM_BarrelStiffener', (-4.0, 0.0, 7.2), 70),
    ('SM_Canister', (-5.8, 0.0, 5.4), 25),
]
# the barrel FBXs come in lying along Z, so stand them up; the crate FBX lost its 3x object scale on export
PITCH = {'SM_Barrel': -90.0, 'SM_BarrelCut': -90.0, 'SM_BarrelStiffener': -90.0}
SCALE = {'SM_Crate': 3.0}


def main():
    tex_root = os.path.join(DST, 'Textures')
    manifest = {'materials': [], 'models': []}
    for uname, src, s in MATS:
        d = os.path.join(tex_root, uname)
        os.makedirs(d, exist_ok=True)
        rel = lambda f: f"{UNITY_ROOT}/Textures/{uname}/{f}"
        entry = {'name': uname, 'src': src, 'baseColor': '', 'normal': '', 'metallicSmoothness': '', 'occlusion': '', 'emission': ''}
        ext = os.path.splitext(s['base'])[1]
        shutil.copy(s['base'], os.path.join(d, f'T_{uname[2:]}_BaseColor{ext}')); entry['baseColor'] = rel(f'T_{uname[2:]}_BaseColor{ext}')
        ext = os.path.splitext(s['normal'])[1]
        shutil.copy(s['normal'], os.path.join(d, f'T_{uname[2:]}_Normal{ext}')); entry['normal'] = rel(f'T_{uname[2:]}_Normal{ext}')
        if 'orm' in s:
            orm = arr(s['orm'])
            ao, rough, metal = orm[..., 0], orm[..., 1], orm[..., 2]
        else:
            rough = gray(s['rough'])
            metal = gray(s['metal']) if s.get('metal') else np.zeros_like(rough)
            ao = gray(s['ao']) if s.get('ao') else None
            if metal.shape != rough.shape:
                metal = np.asarray(Image.fromarray((metal * 255).astype(np.uint8)).resize(rough.shape[::-1]), dtype=np.float32) / 255.0
        ms = np.stack([metal, metal, metal, 1.0 - rough], -1)
        Image.fromarray((np.clip(ms, 0, 1) * 255 + 0.5).astype(np.uint8), 'RGBA').save(os.path.join(d, f'T_{uname[2:]}_MetallicSmoothness.png'))
        entry['metallicSmoothness'] = rel(f'T_{uname[2:]}_MetallicSmoothness.png')
        if ao is not None:
            Image.fromarray((np.clip(ao, 0, 1) * 255 + 0.5).astype(np.uint8), 'L').save(os.path.join(d, f'T_{uname[2:]}_AO.png'))
            entry['occlusion'] = rel(f'T_{uname[2:]}_AO.png')
        if s.get('emis'):
            shutil.copy(s['emis'], os.path.join(d, f'T_{uname[2:]}_Emission.png')); entry['emission'] = rel(f'T_{uname[2:]}_Emission.png')
        manifest['materials'].append(entry)
        print('ok', uname)
    for name, pos, yaw in PLACE:
        manifest['models'].append({'fbx': f"{UNITY_ROOT}/Models/{name}.fbx", 'name': name, 'position': list(pos), 'yaw': yaw,
                                   'pitch': PITCH.get(name, 0.0), 'scale': SCALE.get(name, 1.0)})
    with open(os.path.join(DST, 'props_manifest.json'), 'w') as f:
        json.dump(manifest, f, indent=1)


if __name__ == '__main__':
    main()
