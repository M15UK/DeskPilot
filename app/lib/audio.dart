import 'package:deskpilot/look.dart';
import 'package:flutter/material.dart';

/// An audio change for the PC, sent as the `audio` message: an app's
/// volume or mute, or which output plays (see docs/PROTOCOL.md).
typedef AudioCommand = Map<String, Object>;

/// An app making sound on the PC, with its volume from 0 to 100.
class AppVolume {
  const AppVolume({
    required this.app,
    required this.name,
    required this.volume,
    required this.muted,
  });

  final String app;
  final String name;
  final int volume;
  final bool muted;
}

/// A speaker or headset the PC can play through.
class AudioOutput {
  const AudioOutput({
    required this.id,
    required this.name,
    required this.current,
  });

  final String id;
  final String name;
  final bool current;
}

/// The PC's volume mixer and outputs.
class AudioState {
  const AudioState({this.apps = const [], this.outputs = const []});

  final List<AppVolume> apps;
  final List<AudioOutput> outputs;

  /// Reads the PC's `audio` message.
  static AudioState? fromJson(Object? json) {
    if (json is! Map<String, Object?>) return null;
    return AudioState(
      apps: [
        for (final app in _list(json['apps']))
          if (app case {
            'app': final String key,
            'name': final String name,
            'volume': final num volume,
            'muted': final bool muted,
          })
            AppVolume(
              app: key,
              name: name,
              volume: volume.round().clamp(0, 100),
              muted: muted,
            ),
      ],
      outputs: [
        for (final output in _list(json['outputs']))
          if (output case {
            'id': final String id,
            'name': final String name,
            'current': final bool current,
          })
            AudioOutput(id: id, name: name, current: current),
      ],
    );
  }
}

List<Map<String, Object?>> _list(Object? json) => [
  if (json is List)
    for (final item in json)
      if (item is Map<String, Object?>) item,
];

/// What an audio tile says before the PC has said anything.
Widget _waiting(DeckLook look, String text) => Center(
  child: Text(
    text,
    textAlign: TextAlign.center,
    style: TextStyle(color: look.muted),
  ),
);

Widget _title(DeckLook look, IconData icon, String text) => Padding(
  padding: const EdgeInsets.only(bottom: 6),
  child: Row(
    spacing: 6,
    children: [
      Icon(icon, size: 18, color: look.muted),
      Text(
        text,
        style: TextStyle(color: look.muted, fontWeight: FontWeight.w600),
      ),
    ],
  ),
);

/// The volume mixer: a slider and a mute button for each app making sound on
/// the PC. The controls are off while [onAudio] is null.
class MixerTile extends StatelessWidget {
  const MixerTile({super.key, required this.audio, required this.onAudio});

  final AudioState? audio;
  final ValueChanged<AudioCommand>? onAudio;

  @override
  Widget build(BuildContext context) {
    final look = DeckLook.of(context);
    final apps = audio?.apps;
    return Card(
      child: Padding(
        padding: const EdgeInsets.fromLTRB(12, 10, 4, 4),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            _title(look, Icons.tune_rounded, 'Volume'),
            Expanded(
              child: switch (apps) {
                null => _waiting(look, 'Waiting for your PC'),
                [] => _waiting(look, 'No app is making sound'),
                final apps => ListView(
                  padding: EdgeInsets.zero,
                  children: [
                    for (final app in apps)
                      _AppSlider(
                        key: ValueKey(app.app),
                        app: app,
                        onAudio: onAudio,
                      ),
                  ],
                ),
              },
            ),
          ],
        ),
      ),
    );
  }
}

class _AppSlider extends StatefulWidget {
  const _AppSlider({super.key, required this.app, required this.onAudio});

  final AppVolume app;
  final ValueChanged<AudioCommand>? onAudio;

  @override
  State<_AppSlider> createState() => _AppSliderState();
}

class _AppSliderState extends State<_AppSlider> {
  // The PC reads the mixer once a second, so after letting go the slider
  // stays where it was dropped instead of jumping back.
  static const _catchUp = Duration(seconds: 2);

  double? _dragging;
  (double, DateTime)? _dropped;

  double get _shown {
    if (_dragging case final at?) return at;
    if (_dropped case (final at, final droppedAt)
        when DateTime.now().difference(droppedAt) < _catchUp) {
      return at;
    }
    return widget.app.volume.toDouble();
  }

  @override
  Widget build(BuildContext context) {
    final look = DeckLook.of(context);
    final app = widget.app;
    final send = widget.onAudio;
    final volume = _shown;
    return Row(
      children: [
        Expanded(
          flex: 2,
          child: Text(
            app.name,
            maxLines: 1,
            overflow: TextOverflow.ellipsis,
            style: TextStyle(color: app.muted ? look.muted : look.text),
          ),
        ),
        Expanded(
          flex: 3,
          child: Slider(
            value: volume,
            max: 100,
            label: '${volume.round()}%',
            semanticFormatterCallback: (value) =>
                '${app.name} ${value.round()} percent',
            onChanged: send == null
                ? null
                : (value) => setState(() => _dragging = value),
            onChangeEnd: send == null
                ? null
                : (value) {
                    setState(() {
                      _dragging = null;
                      _dropped = (value, DateTime.now());
                    });
                    send({
                      'action': 'volume',
                      'app': app.app,
                      'volume': value.round(),
                    });
                  },
          ),
        ),
        IconButton(
          tooltip: app.muted ? 'Unmute ${app.name}' : 'Mute ${app.name}',
          visualDensity: VisualDensity.compact,
          color: app.muted ? look.accent : look.muted,
          onPressed: send == null
              ? null
              : () => send({
                  'action': 'mute',
                  'app': app.app,
                  'muted': !app.muted,
                }),
          icon: Icon(
            app.muted ? Icons.volume_off_rounded : Icons.volume_up_rounded,
          ),
        ),
      ],
    );
  }
}

/// Windows names outputs "Speakers (Realtek(R) Audio)": the output, then its
/// sound card, which reads better on a line of its own.
(String, String?) _splitName(String name) {
  final open = name.indexOf(' (');
  return open > 0 && name.endsWith(')')
      ? (name.substring(0, open), name.substring(open + 2, name.length - 1))
      : (name, null);
}

/// The PC's speakers and headsets: tap one to play through it.
class OutputsTile extends StatelessWidget {
  const OutputsTile({super.key, required this.audio, required this.onAudio});

  final AudioState? audio;
  final ValueChanged<AudioCommand>? onAudio;

  static final _headset = RegExp(
    'headset|headphone|earbud|airpods|buds',
    caseSensitive: false,
  );

  @override
  Widget build(BuildContext context) {
    final look = DeckLook.of(context);
    final send = onAudio;
    // The one playing now first, so it's in sight even with many outputs.
    final outputs = switch (audio?.outputs) {
      final all? => [
        for (final output in all)
          if (output.current) output,
        for (final output in all)
          if (!output.current) output,
      ],
      null => null,
    };
    return Card(
      child: Padding(
        padding: const EdgeInsets.fromLTRB(12, 10, 12, 8),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            _title(look, Icons.speaker_rounded, 'Sound output'),
            Expanded(
              child: switch (outputs) {
                null => _waiting(look, 'Waiting for your PC'),
                [] => _waiting(look, 'No speakers or headsets found'),
                final outputs => ListView(
                  padding: EdgeInsets.zero,
                  children: [
                    for (final output in outputs)
                      ListTile(
                        dense: true,
                        contentPadding: const EdgeInsets.symmetric(
                          horizontal: 4,
                        ),
                        selected: output.current,
                        selectedColor: look.accent,
                        leading: Icon(
                          _headset.hasMatch(output.name)
                              ? Icons.headphones_rounded
                              : Icons.speaker_rounded,
                        ),
                        title: Text(
                          _splitName(output.name).$1,
                          maxLines: 1,
                          overflow: TextOverflow.ellipsis,
                        ),
                        subtitle: switch (_splitName(output.name).$2) {
                          final card? => Text(
                            card,
                            maxLines: 1,
                            overflow: TextOverflow.ellipsis,
                          ),
                          null => null,
                        },
                        trailing: output.current
                            ? const Icon(
                                Icons.check_rounded,
                                semanticLabel: 'Playing here',
                              )
                            : null,
                        onTap: send == null || output.current
                            ? null
                            : () => send({'action': 'output', 'id': output.id}),
                      ),
                  ],
                ),
              },
            ),
          ],
        ),
      ),
    );
  }
}
