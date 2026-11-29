import 'package:deskpilot/deck.dart';
import 'package:deskpilot/look.dart';
import 'package:deskpilot/plugins.dart';
import 'package:deskpilot/tiles.dart';
import 'package:flutter/material.dart';

/// An action picked to add: ready to add straight away, or needing settings
/// first (keys to press, what to open, photos), an opening size in cells,
/// and for a ready made button its [label] and [icon].
typedef PickedAction = ({
  ButtonAction action,
  bool needsSettings,
  (int, int)? cells,
  String? label,
  String? icon,
});

/// Everything a button can do, by plugin with a search, like the actions
/// list of the popular deck apps. Returns the [PickedAction].
class ActionPicker extends StatefulWidget {
  const ActionPicker({super.key, this.canBeFolder = true});

  /// False inside a folder: folders don't hold folders.
  final bool canBeFolder;

  @override
  State<ActionPicker> createState() => _ActionPickerState();
}

class _ActionPickerState extends State<ActionPicker> {
  final _search = TextEditingController();

  @override
  void dispose() {
    _search.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final look = DeckLook.of(context);
    final words = _search.text.trim().toLowerCase();
    final shown = [
      for (final plugin in builtInPlugins(canBeFolder: widget.canBeFolder))
        if (plugin.ready)
          (
            plugin: plugin,
            actions: [
              for (final action in plugin.actions)
                if (words.isEmpty ||
                    action.name.toLowerCase().contains(words) ||
                    plugin.name.toLowerCase().contains(words))
                  action,
            ],
          ),
    ].where((group) => group.actions.isNotEmpty).toList();
    return Dialog(
      child: ConstrainedBox(
        constraints: const BoxConstraints(maxWidth: 720, maxHeight: 640),
        child: Column(
          children: [
            Padding(
              padding: const EdgeInsets.fromLTRB(20, 16, 8, 0),
              child: Row(
                children: [
                  Expanded(
                    child: Text(
                      'Add a button',
                      style: Theme.of(context).textTheme.titleLarge,
                    ),
                  ),
                  IconButton(
                    tooltip: 'Close',
                    onPressed: () => Navigator.of(context).pop(),
                    icon: const Icon(Icons.close_rounded),
                  ),
                ],
              ),
            ),
            Padding(
              padding: const EdgeInsets.fromLTRB(20, 8, 20, 8),
              child: TextField(
                controller: _search,
                onChanged: (_) => setState(() {}),
                decoration: const InputDecoration(
                  prefixIcon: Icon(Icons.search_rounded),
                  hintText: 'Search actions and plugins',
                ),
              ),
            ),
            Expanded(
              child: shown.isEmpty
                  ? Center(
                      child: Text(
                        'Nothing matches "$words".',
                        style: TextStyle(color: look.muted),
                      ),
                    )
                  : ListView(
                      padding: const EdgeInsets.fromLTRB(20, 8, 20, 20),
                      children: [
                        for (final (:plugin, :actions) in shown) ...[
                          Padding(
                            padding: const EdgeInsets.only(top: 12, bottom: 8),
                            child: Row(
                              spacing: 8,
                              children: [
                                pluginIcon(plugin, size: 24),
                                Text(
                                  plugin.name,
                                  style: TextStyle(
                                    color: look.accent,
                                    fontWeight: FontWeight.w600,
                                  ),
                                ),
                              ],
                            ),
                          ),
                          Wrap(
                            spacing: 10,
                            runSpacing: 10,
                            children: [
                              for (final action in actions)
                                _Card(action: action),
                            ],
                          ),
                        ],
                      ],
                    ),
            ),
          ],
        ),
      ),
    );
  }
}

class _Card extends StatelessWidget {
  const _Card({required this.action});

  final PluginAction action;

  @override
  Widget build(BuildContext context) {
    final sample = DeckButton(
      id: '',
      label: action.name,
      action: action.action,
      icon: action.icon,
    );
    return SizedBox(
      width: 116,
      height: 96,
      child: KeyTile(
        icon: buttonIcon(sample),
        label: action.name,
        color: buttonColor(sample),
        onTap: () => Navigator.of(context).pop<PickedAction>((
          action: action.action,
          needsSettings: action.needsSettings,
          cells: action.cells,
          label: action.label,
          icon: action.icon,
        )),
      ),
    );
  }
}
