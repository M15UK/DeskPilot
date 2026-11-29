import 'dart:convert';

import 'package:deskpilot/agent_connection.dart';
import 'package:deskpilot/audio.dart';
import 'package:deskpilot/deck.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

const _audio = AudioState(
  apps: [
    AppVolume(app: 'brave', name: 'Brave Browser', volume: 80, muted: false),
    AppVolume(app: 'discord', name: 'Discord', volume: 40, muted: true),
  ],
  outputs: [
    AudioOutput(id: 'speakers', name: 'Speakers (Realtek)', current: true),
    AudioOutput(id: 'headset', name: 'Headset (HyperX)', current: false),
  ],
);

Widget host(Widget tile) => MaterialApp(
  home: Scaffold(
    body: Center(child: SizedBox(width: 420, height: 260, child: tile)),
  ),
);

void main() {
  test('reads the mixer and outputs, skipping broken ones', () {
    final event = readEvent(
      jsonEncode({
        'type': 'audio',
        'audio': {
          'apps': [
            {'app': 'brave', 'name': 'Brave', 'volume': 80, 'muted': false},
            {'app': 'broken'},
            {'app': 'loud', 'name': 'Loud', 'volume': 140, 'muted': false},
          ],
          'outputs': [
            {'id': 'a', 'name': 'Speakers', 'current': true},
            'junk',
          ],
        },
      }),
    );

    final audio = (event as AudioChanged).audio!;
    expect([for (final app in audio.apps) app.app], ['brave', 'loud']);
    expect(audio.apps.last.volume, 100);
    expect(audio.outputs.single.current, isTrue);
  });

  test('the mixer and outputs tiles keep their kind in the deck', () {
    for (final action in [const MixerAction(), const OutputsAction()]) {
      expect(
        ButtonAction.fromJson(action.toJson()).runtimeType,
        action.runtimeType,
      );
    }
  });

  testWidgets('dragging an app slider sets its volume when let go', (
    tester,
  ) async {
    final sent = <AudioCommand>[];
    await tester.pumpWidget(host(MixerTile(audio: _audio, onAudio: sent.add)));

    await tester.drag(find.byType(Slider).first, const Offset(-60, 0));
    await tester.pumpAndSettle();

    expect(sent.single['action'], 'volume');
    expect(sent.single['app'], 'brave');
    expect(sent.single['volume'] as int, lessThan(80));
  });

  testWidgets('the mute button mutes and unmutes an app', (tester) async {
    final sent = <AudioCommand>[];
    await tester.pumpWidget(host(MixerTile(audio: _audio, onAudio: sent.add)));

    await tester.tap(find.byTooltip('Mute Brave Browser'));
    await tester.tap(find.byTooltip('Unmute Discord'));

    expect(sent, [
      {'action': 'mute', 'app': 'brave', 'muted': true},
      {'action': 'mute', 'app': 'discord', 'muted': false},
    ]);
  });

  testWidgets('a tap on an output plays through it', (tester) async {
    final sent = <AudioCommand>[];
    await tester.pumpWidget(
      host(OutputsTile(audio: _audio, onAudio: sent.add)),
    );

    await tester.tap(find.text('Speakers'));
    await tester.tap(find.text('Headset'));

    expect(find.byIcon(Icons.headphones_rounded), findsOneWidget);
    expect(sent, [
      {'action': 'output', 'id': 'headset'},
    ], reason: 'the output playing now has nothing to switch to');
  });

  testWidgets('the output playing now comes first, names split from cards', (
    tester,
  ) async {
    const outputs = AudioState(
      outputs: [
        AudioOutput(
          id: 'a',
          name: 'CABLE Input (VB-Audio Cable)',
          current: false,
        ),
        AudioOutput(
          id: 'b',
          name: 'Realtek Digital Output (Realtek(R) Audio)',
          current: true,
        ),
        AudioOutput(id: 'c', name: 'Monitor', current: false),
      ],
    );
    await tester.pumpWidget(host(OutputsTile(audio: outputs, onAudio: (_) {})));

    final names = [
      for (final tile in tester.widgetList<ListTile>(find.byType(ListTile)))
        ((tile.title! as Text).data, (tile.subtitle as Text?)?.data),
    ];
    expect(names, [
      ('Realtek Digital Output', 'Realtek(R) Audio'),
      ('CABLE Input', 'VB-Audio Cable'),
      ('Monitor', null),
    ]);
  });

  testWidgets('the tiles wait for the PC and stay still while editing', (
    tester,
  ) async {
    await tester.pumpWidget(host(const MixerTile(audio: null, onAudio: null)));
    expect(find.text('Waiting for your PC'), findsOneWidget);

    await tester.pumpWidget(
      host(const MixerTile(audio: _audio, onAudio: null)),
    );
    await tester.tap(find.byTooltip('Mute Brave Browser'));
    expect(tester.takeException(), isNull);

    await tester.pumpWidget(
      host(const OutputsTile(audio: AudioState(), onAudio: null)),
    );
    expect(find.text('No speakers or headsets found'), findsOneWidget);
  });
}
