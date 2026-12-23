"""Generates the DFUVR SteamVR action manifest and default binding files.

Run from the repo root. Cross-checks the action paths against SteamVRInputBackend.cs.
"""
import io
import json
import os
import re

OUT = 'DFUVR/GameFolderFiles/BepInEx/plugins/DFUVR_Input'
G = '/actions/game/in/'
M = '/actions/menu/in/'
H = '/actions/hands/in/'
HAPTIC = '/actions/hands/out/haptic'

GAME_BOOL = [
    ('run', 'Run'), ('crouch', 'Crouch'), ('jump', 'Jump'), ('inventory', 'Inventory'),
    ('cast_spell', 'Cast Spell'), ('recast_spell', 'Recast Last Spell'), ('use_magic_item', 'Use Magic Item'),
    ('pause', 'Pause Menu'), ('quick_menu', 'Quick Menu'),
    ('pause_or_quick_menu', 'Pause (tap) / Quick Menu (hold)'),
    ('travel_map', 'Travel Map'), ('automap', 'Automap'), ('journal', 'Journal'),
    ('character_sheet', 'Character Sheet'), ('rest', 'Rest'), ('transport', 'Transport'),
    ('cycle_interaction_mode', 'Cycle Interaction Mode'),
    ('steal_mode', 'Steal Mode'), ('grab_mode', 'Grab Mode'), ('info_mode', 'Info Mode'), ('talk_mode', 'Talk Mode'),
    ('quick_save', 'Quick Save'), ('quick_load', 'Quick Load'),
]
OPTIONAL = {'pause', 'quick_menu', 'steal_mode', 'grab_mode', 'info_mode', 'talk_mode', 'quick_save', 'quick_load'}

actions = [
    {'name': G + 'move', 'type': 'vector2', 'requirement': 'mandatory'},
    {'name': G + 'turn', 'type': 'vector2', 'requirement': 'suggested'},
]
actions += [{'name': G + n, 'type': 'boolean', 'requirement': 'optional' if n in OPTIONAL else 'suggested'} for n, _ in GAME_BOOL]
actions += [
    {'name': M + 'select', 'type': 'boolean', 'requirement': 'suggested'},
    {'name': M + 'back', 'type': 'boolean', 'requirement': 'mandatory'},
    {'name': M + 'info', 'type': 'boolean', 'requirement': 'suggested'},
    {'name': M + 'scroll', 'type': 'vector2', 'requirement': 'suggested'},
    {'name': H + 'trigger', 'type': 'vector1', 'requirement': 'mandatory'},
    {'name': H + 'grab', 'type': 'boolean', 'requirement': 'mandatory'},
    {'name': H + 'index_touch', 'type': 'boolean', 'requirement': 'optional'},
    {'name': H + 'thumb_touch', 'type': 'boolean', 'requirement': 'optional'},
    {'name': H + 'vr_settings', 'type': 'boolean', 'requirement': 'optional'},
    {'name': H + 'stick', 'type': 'vector2', 'requirement': 'optional'},
    {'name': H + 'pointer', 'type': 'pose', 'requirement': 'mandatory'},
    {'name': H + 'raw_pose', 'type': 'pose', 'requirement': 'mandatory'},
    {'name': HAPTIC, 'type': 'vibration', 'requirement': 'optional'},
    {'name': H + 'skeleton_left', 'type': 'skeleton', 'skeleton': '/skeleton/hand/left', 'requirement': 'optional'},
    {'name': H + 'skeleton_right', 'type': 'skeleton', 'skeleton': '/skeleton/hand/right', 'requirement': 'optional'},
]

loc = {
    'language_tag': 'en_US',
    '/actions/game': 'Gameplay', '/actions/menu': 'Menus', '/actions/hands': 'Hands',
    G + 'move': 'Move', G + 'turn': 'Turn',
    M + 'select': 'Menu Select (click)', M + 'back': 'Menu Back / Close',
    M + 'info': 'Menu Info (right click)', M + 'scroll': 'Menu Scroll',
    H + 'trigger': 'Trigger (attack, bow, UI click)', H + 'grab': 'Grab (weapon, activate, climb)',
    H + 'index_touch': 'Index Finger on Trigger (hand pose)', H + 'thumb_touch': 'Thumb Resting (hand pose)',
    H + 'vr_settings': 'VR Settings (hold on both hands for half a second)',
    H + 'stick': 'Thumbstick (turn and zoom the automap)',
    H + 'pointer': 'Laser Pointer Pose', H + 'raw_pose': 'Controller Raw Pose', HAPTIC: 'Haptics',
    H + 'skeleton_left': 'Left Hand Skeleton', H + 'skeleton_right': 'Right Hand Skeleton',
}
for n, label in GAME_BOOL:
    loc[G + n] = label

TYPES = ['frame_controller', 'oculus_touch', 'knuckles', 'vive_controller']
manifest = {
    'actions': actions,
    'action_sets': [
        {'name': '/actions/game', 'usage': 'single'},
        {'name': '/actions/menu', 'usage': 'single'},
        {'name': '/actions/hands', 'usage': 'leftright'},
    ],
    'default_bindings': [{'controller_type': t, 'binding_url': 'bindings_%s.json' % t} for t in TYPES],
    'localization': [loc],
}

L = '/user/hand/left/input/'
R = '/user/hand/right/input/'


def btn(path, action, mode='button', inp='click'):
    return {'path': path, 'mode': mode, 'inputs': {inp: {'output': action}}}


def stick(path, position, click=None):
    source = {'path': path, 'mode': 'joystick', 'inputs': {'position': {'output': position}}}
    if click:
        source['inputs']['click'] = {'output': click}
    return source


# The hand's pose comes from which fingers rest on the controller: the index on the trigger, the thumb on
# any of the inputs it reaches (thumb_inputs: (input, mode) per hand). settings_inputs: (input, mode) per
# hand whose click is the VR settings chord; held on both hands for half a second it opens the window.
# The first of thumb_inputs is the hand's own stick (the automap's console moves the map with it).
def hands(grip_mode, grip_input, trigger_touch, thumb_inputs, settings_inputs):
    sources = []
    for side in ('left', 'right'):
        trigger = {'pull': {'output': H + 'trigger'}}
        if trigger_touch:
            trigger['touch'] = {'output': H + 'index_touch'}
        sources.append({'path': '/user/hand/%s/input/trigger' % side, 'mode': 'trigger', 'inputs': trigger})
        sources.append({'path': '/user/hand/%s/input/grip' % side, 'mode': grip_mode, 'inputs': {grip_input: {'output': H + 'grab'}}})
        # One source per input and mode, carrying its touch and its click
        by_input = {}
        for name, mode in thumb_inputs[side]:
            source = {'path': '/user/hand/%s/input/%s' % (side, name), 'mode': mode, 'inputs': {'touch': {'output': H + 'thumb_touch'}}}
            by_input[(name, mode)] = source
            sources.append(source)
        by_input[thumb_inputs[side][0]]['inputs']['position'] = {'output': H + 'stick'}
        for name, mode in settings_inputs[side]:
            source = by_input.get((name, mode))
            if source is None:
                source = {'path': '/user/hand/%s/input/%s' % (side, name), 'mode': mode, 'inputs': {}}
                by_input[(name, mode)] = source
                sources.append(source)
            source['inputs']['click'] = {'output': H + 'vr_settings'}
    return {
        'sources': sources,
        'poses': [{'output': H + action, 'path': '/user/hand/%s/pose/%s' % (side, component)}
                  for side in ('left', 'right') for action, component in (('pointer', 'tip'), ('raw_pose', 'raw'))],
        'haptics': [{'output': HAPTIC, 'path': '/user/hand/%s/output/haptic' % side} for side in ('left', 'right')],
        'skeleton': [{'output': H + 'skeleton_%s' % side, 'path': '/user/hand/%s/input/skeleton/%s' % (side, side)}
                     for side in ('left', 'right')],
    }


def binding(controller_type, game, menu, thumb_inputs, settings_inputs, grip=('button', 'click'), trigger_touch=True):
    return {
        'controller_type': controller_type,
        'name': 'DFUVR default',
        'description': 'Daggerfall Unity VR default bindings',
        'bindings': {
            '/actions/game': {'sources': game},
            '/actions/menu': {'sources': menu},
            '/actions/hands': hands(grip[0], grip[1], trigger_touch, thumb_inputs, settings_inputs),
        },
    }


files = {
    # Steam Frame: A B X Y and Menu on the right, D-pad and View on the left, a bumper above each trigger.
    # Face buttons match the other controllers; the extra buttons open the menus directly.
    'frame_controller': binding(
        'frame_controller',
        [stick(L + 'thumbstick', G + 'move', G + 'run'), stick(R + 'thumbstick', G + 'turn', G + 'crouch'),
         btn(R + 'a', G + 'jump'), btn(R + 'b', G + 'inventory'),
         btn(R + 'x', G + 'cast_spell'), btn(R + 'y', G + 'recast_spell'),
         btn(R + 'menu', G + 'pause_or_quick_menu'), btn(L + 'view', G + 'quick_menu'),
         btn(L + 'dpad_up', G + 'travel_map'), btn(L + 'dpad_down', G + 'automap'),
         btn(L + 'dpad_left', G + 'journal'), btn(L + 'dpad_right', G + 'character_sheet'),
         btn(R + 'bumper', G + 'use_magic_item'), btn(L + 'bumper', G + 'cycle_interaction_mode')],
        [btn(R + 'a', M + 'select'), btn(R + 'b', M + 'back'), btn(R + 'menu', M + 'back'), btn(L + 'view', M + 'back'),
         btn(R + 'y', M + 'info'), stick(R + 'thumbstick', M + 'scroll')],
        {'left': [('thumbstick', 'joystick')],
         'right': [('thumbstick', 'joystick'), ('a', 'button'), ('b', 'button'), ('x', 'button'), ('y', 'button')]},
        # Both thumbsticks in, or View + Menu
        {'left': [('thumbstick', 'joystick'), ('view', 'button')], 'right': [('thumbstick', 'joystick'), ('menu', 'button')]}),
    # Quest / Touch: A B on the right, X Y and menu on the left (SteamVR calls Touch's left menu button "system")
    'oculus_touch': binding(
        'oculus_touch',
        [stick(L + 'joystick', G + 'move', G + 'run'), stick(R + 'joystick', G + 'turn', G + 'crouch'),
         btn(R + 'a', G + 'jump'), btn(R + 'b', G + 'inventory'),
         btn(L + 'x', G + 'cast_spell'), btn(L + 'y', G + 'recast_spell'),
         btn(L + 'system', G + 'pause_or_quick_menu')],
        [btn(R + 'a', M + 'select'), btn(R + 'b', M + 'back'), btn(L + 'system', M + 'back'),
         btn(L + 'y', M + 'info'), stick(R + 'joystick', M + 'scroll')],
        {'left': [('joystick', 'joystick'), ('x', 'button'), ('y', 'button'), ('thumbrest', 'button')],
         'right': [('joystick', 'joystick'), ('a', 'button'), ('b', 'button'), ('thumbrest', 'button')]},
        {side: [('joystick', 'joystick')] for side in ('left', 'right')}),
    # Index: A B on each hand (left A/B stand in for X/Y); no menu button, so left trackpad click
    'knuckles': binding(
        'knuckles',
        [stick(L + 'thumbstick', G + 'move', G + 'run'), stick(R + 'thumbstick', G + 'turn', G + 'crouch'),
         btn(R + 'a', G + 'jump'), btn(R + 'b', G + 'inventory'),
         btn(L + 'a', G + 'cast_spell'), btn(L + 'b', G + 'recast_spell'),
         btn(L + 'trackpad', G + 'pause_or_quick_menu')],
        [btn(R + 'a', M + 'select'), btn(R + 'b', M + 'back'), btn(L + 'trackpad', M + 'back'),
         btn(L + 'b', M + 'info'), stick(R + 'thumbstick', M + 'scroll')],
        {side: [('thumbstick', 'joystick'), ('a', 'button'), ('b', 'button'), ('trackpad', 'trackpad')] for side in ('left', 'right')},
        {side: [('thumbstick', 'joystick')] for side in ('left', 'right')},
        grip=('grab', 'grab')),
    # Vive wands: trackpads as sticks, right trackpad clicks as a d-pad
    'vive_controller': binding(
        'vive_controller',
        [stick(L + 'trackpad', G + 'move', G + 'run'),
         {'path': R + 'trackpad', 'mode': 'joystick', 'inputs': {'position': {'output': G + 'turn'}}},
         {'path': R + 'trackpad', 'mode': 'dpad', 'parameters': {'sub_mode': 'click'},
          'inputs': {'north': {'output': G + 'jump'}, 'south': {'output': G + 'crouch'},
                     'west': {'output': G + 'cast_spell'}, 'east': {'output': G + 'recast_spell'}}},
         btn(R + 'application_menu', G + 'inventory'), btn(L + 'application_menu', G + 'pause_or_quick_menu')],
        [btn(R + 'application_menu', M + 'back'), btn(L + 'application_menu', M + 'back'),
         btn(R + 'trackpad', M + 'info'), stick(L + 'trackpad', M + 'scroll')],
        # The wands' triggers don't sense touch
        {side: [('trackpad', 'trackpad')] for side in ('left', 'right')},
        # Both trackpads clicked
        {side: [('trackpad', 'trackpad')] for side in ('left', 'right')},
        trigger_touch=False),
}

os.makedirs(OUT, exist_ok=True)
with io.open(OUT + '/actions.json', 'w', newline='\r\n') as f:
    json.dump(manifest, f, indent=2)
for controller_type, data in files.items():
    with io.open(OUT + '/bindings_%s.json' % controller_type, 'w', newline='\r\n') as f:
        json.dump(data, f, indent=2)

cs = io.open('DFUVR/VRInput/SteamVRInputBackend.cs', encoding='utf-8').read()
used = set(re.findall(r'"(/actions/[a-z]+/(?:in|out)/[a-z_]+)"', cs))
names = {a['name'] for a in actions}
bound = set()
for data in files.values():
    bound |= set(re.findall(r'"output": "([^"]+)"', json.dumps(data)))
print('in C# but not manifest:', sorted(used - names))
print('in manifest but not C#:', sorted(names - used))
print('bound but not in manifest:', sorted(bound - names))
