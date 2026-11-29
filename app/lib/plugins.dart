import 'package:deskpilot/deck.dart';
import 'package:deskpilot/look.dart';
import 'package:flutter/material.dart';

/// One thing a plugin adds to a page: ready to drop on it, or needing
/// settings first (keys to press, what to open, photos). [label] and [icon]
/// name a ready made button; [cells] is a tile's opening size.
typedef PluginAction = ({
  String name,
  ButtonAction action,
  bool needsSettings,
  (int, int)? cells,
  String? label,
  String? icon,
});

PluginAction _action(
  String name,
  ButtonAction action, {
  bool needsSettings = false,
  (int, int)? cells,
  String? icon,
  bool namesTheButton = false,
}) => (
  name: name,
  action: action,
  needsSettings: needsSettings,
  cells: cells,
  label: namesTheButton ? name : null,
  icon: icon,
);

/// A plugin: a set of buttons and tiles for one app or job, with its own
/// icon. The ten most popular kinds come built in; a plugin without
/// [actions] is still being made.
class Plugin {
  const Plugin({
    required this.name,
    required this.icon,
    required this.color,
    required this.about,
    this.actions = const [],
  });

  final String name;
  final IconData icon;
  final Color color;
  final String about;
  final List<PluginAction> actions;

  bool get ready => actions.isNotEmpty;
}

/// DeskPilot's own plugins, in the order the actions list shows them.
/// [canBeFolder] is false inside a folder, where folders can't go.
List<Plugin> builtInPlugins({bool canBeFolder = true}) => [
  Plugin(
    name: 'Music',
    icon: Icons.music_note_rounded,
    color: deckColors['teal']!,
    about:
        'Play, pause, skip and volume, and a music player tile with the '
        'cover. With YouTube Music it adds the queue and your playlists: '
        'on your PC, open DeskPilot and click Music extension to add it to '
        'your browser.',
    actions: [
      for (final MapEntry(:key, :value) in mediaKeys.entries)
        _action(value, MediaAction(key)),
      _action('Music player', const MusicAction(), cells: (3, 1)),
    ],
  ),
  Plugin(
    name: 'PC stats',
    icon: Icons.memory_rounded,
    color: deckColors['blue']!,
    about:
        'CPU, GPU and RAM load, temperatures and FPS, as numbers, gauges '
        'or charts.',
    actions: _stats(sim: false),
  ),
  Plugin(
    name: 'Assetto Corsa',
    icon: Icons.sports_motorsports_rounded,
    color: deckColors['red']!,
    about:
        'Speed, gear, delta, fuel, tyres, flags and lap times while you '
        'drive, also in Assetto Corsa Competizione.',
    actions: [
      ..._stats(sim: true),
      _action('Tyres', const TyresAction(), cells: (2, 2)),
    ],
  ),
  Plugin(
    name: 'PC tools',
    icon: Icons.build_rounded,
    color: deckColors['amber']!,
    about:
        'Screenshots, Task Manager, the desktop, closing a stuck app, and '
        'saving an instant replay.',
    actions: [
      for (final (name, keys, icon) in _pcTools)
        _action(name, KeysAction([keys]), icon: icon, namesTheButton: true),
    ],
  ),
  Plugin(
    name: 'Macros',
    icon: Icons.keyboard_rounded,
    color: deckColors['purple']!,
    about:
        'Any key shortcut. Type several, like Ctrl+C, Alt+Tab, Ctrl+V, and '
        'they run one after another.',
    actions: [
      _action('Key shortcut', const KeysAction([]), needsSettings: true),
    ],
  ),
  Plugin(
    name: 'Launcher',
    icon: Icons.rocket_launch_rounded,
    color: deckColors['pink']!,
    about: 'Open any app, game, file, folder or website.',
    actions: [
      _action(
        'Open an app or website',
        const OpenAction(''),
        needsSettings: true,
      ),
    ],
  ),
  Plugin(
    name: 'Basics',
    icon: Icons.dashboard_rounded,
    color: deckColors['gray']!,
    about: 'Folders of buttons, a clock and a photo frame.',
    actions: [
      if (canBeFolder) _action('Folder', const FolderAction([])),
      _action('Clock', const ClockAction()),
      _action(
        'Photos',
        const PhotosAction([]),
        needsSettings: true,
        cells: (2, 2),
      ),
    ],
  ),
  Plugin(
    name: 'Discord',
    icon: Icons.headset_mic_rounded,
    color: deckColors['purple']!,
    about:
        'Mute and deafen buttons that light up while on, and leaving '
        'voice: link Discord once by typing discord in the DeskPilot window '
        'on your PC. Or use the key buttons with no linking: in Discord, '
        'Settings, Keybinds, set Toggle Mute to Ctrl+Shift+M and Toggle '
        'Deafen to Ctrl+Shift+D.',
    actions: [
      for (final MapEntry(:key, :value) in discordCommands.entries)
        _action(value, DiscordAction(key)),
      // No Discord app to make: Discord's own keybinds, set once in its
      // Keybinds settings. They work for everyone but don't light up.
      _action(
        'Mute key',
        const KeysAction(['Ctrl+Shift+M']),
        icon: 'mic_off',
        namesTheButton: true,
      ),
      _action(
        'Deafen key',
        const KeysAction(['Ctrl+Shift+D']),
        icon: 'headset_off',
        namesTheButton: true,
      ),
    ],
  ),
  Plugin(
    name: 'Volume per app',
    icon: Icons.tune_rounded,
    color: deckColors['green']!,
    about: 'A slider and mute for each app: the game, Discord, the browser.',
    actions: [_action('Volume mixer', const MixerAction(), cells: (3, 2))],
  ),
  Plugin(
    name: 'Audio device',
    icon: Icons.speaker_rounded,
    color: deckColors['teal']!,
    about: 'Switch between your headset and speakers in one tap.',
    actions: [_action('Sound output', const OutputsAction(), cells: (2, 2))],
  ),
  Plugin(
    name: 'OBS Studio',
    icon: Icons.videocam_rounded,
    color: deckColors['gray']!,
    about: 'Switch scenes, start and stop recording and streaming.',
  ),
];

/// PC tools are Windows' and the graphics drivers' own shortcuts.
const _pcTools = [
  ('Screenshot', 'Win+PrintScreen', 'screenshot'),
  ('Snip an area', 'Win+Shift+S', 'screenshot'),
  ('Task Manager', 'Ctrl+Shift+Esc', 'developer_board'),
  ('Show the desktop', 'Win+D', 'home'),
  ('Close the app', 'Alt+F4', 'power'),
  ('AMD instant replay', 'Ctrl+Shift+S', 'videocam'),
  ('Xbox Game Bar clip', 'Win+Alt+G', 'sports_esports'),
];

List<PluginAction> _stats({required bool sim}) => [
  for (final MapEntry(:key, :value) in statNames.entries)
    if (value.startsWith('Sim: ') == sim)
      _action(
        autoLabel(StatAction(key, 'number')),
        StatAction(
          key,
          key.endsWith('Load') || key == 'rpm' ? 'gauge' : 'number',
        ),
      ),
];

/// The plugin gallery: what each plugin does, and which are ready.
class PluginsPage extends StatelessWidget {
  const PluginsPage({super.key});

  @override
  Widget build(BuildContext context) {
    final look = DeckLook.of(context);
    final plugins = builtInPlugins();
    return Scaffold(
      appBar: AppBar(title: const Text('Plugins')),
      body: ListView(
        padding: const EdgeInsets.fromLTRB(16, 0, 16, 32),
        children: [
          Text(
            'Plugins add buttons and tiles. In edit mode, tap Add button to '
            'put them on a page.',
            style: TextStyle(color: look.muted),
          ),
          const SizedBox(height: 12),
          for (final plugin in plugins)
            ExpansionTile(
              key: PageStorageKey(plugin.name),
              enabled: plugin.ready,
              tilePadding: EdgeInsets.zero,
              leading: pluginIcon(plugin),
              title: Text(plugin.name),
              subtitle: Text(plugin.about),
              trailing: Chip(
                label: Text(plugin.ready ? 'Ready' : 'Coming soon'),
                visualDensity: VisualDensity.compact,
              ),
              childrenPadding: const EdgeInsets.only(left: 56, bottom: 12),
              expandedAlignment: Alignment.centerLeft,
              children: [
                Wrap(
                  spacing: 6,
                  runSpacing: 6,
                  children: [
                    for (final action in plugin.actions)
                      Chip(label: Text(action.name)),
                  ],
                ),
              ],
            ),
          const SizedBox(height: 20),
          Text(
            'Community plugins',
            style: TextStyle(color: look.accent, fontWeight: FontWeight.w600),
          ),
          const SizedBox(height: 6),
          const Text(
            'Free plugins made for the Stream Deck and OpenAction will '
            'install here, from a plugin file on your PC. Coming soon.',
          ),
        ],
      ),
    );
  }
}

/// A plugin's icon on its color, for the gallery and the actions list.
Widget pluginIcon(Plugin plugin, {double size = 40}) => Container(
  width: size,
  height: size,
  decoration: BoxDecoration(
    color: plugin.color.withValues(alpha: 0.18),
    borderRadius: BorderRadius.circular(size / 4),
  ),
  child: Icon(plugin.icon, color: plugin.color, size: size * 0.55),
);
