import 'package:deskpilot/agent_connection.dart';
import 'package:deskpilot/deck.dart';
import 'package:deskpilot/deck_view.dart';
import 'package:deskpilot/discord.dart';
import 'package:deskpilot/editor.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

const _deck = Deck([
  DeckPage(
    name: 'Main',
    buttons: [
      DeckButton(id: 'mute', label: 'Mute', action: DiscordAction('mute')),
      DeckButton(
        id: 'deafen',
        label: 'Deafen',
        action: DiscordAction('deafen'),
      ),
    ],
  ),
]);

const _deafen = DeckButton(
  id: 'deafen',
  label: '',
  action: DiscordAction('deafen'),
);

void main() {
  test('reads Discord from the PC', () {
    final linked = (readEvent(
      '{"type":"discord","discord":{"status":"ready","muted":true,'
      '"deafened":false,"channel":"General"}}',
    ) as DiscordChanged).discord!;
    final notSetUp = (readEvent(
      '{"type":"discord","discord":{"status":"setUp"}}',
    ) as DiscordChanged).discord!;

    expect((linked.ready, linked.muted, linked.deafened), (true, true, false));
    expect(notSetUp.ready, isFalse);
  });

  test('a Discord button keeps what it does in the deck', () {
    for (final command in discordCommands.keys) {
      final read = ButtonAction.fromJson(DiscordAction(command).toJson());
      expect((read as DiscordAction).command, command);
    }
    expect(
      ButtonAction.fromJson({'kind': 'discord', 'command': 'nuke'}),
      isNull,
    );
    expect(autoLabel(const DiscordAction('leave')), 'Leave voice');
  });

  testWidgets('mute lights up with a crossed out mic while you are muted', (
    tester,
  ) async {
    Widget host(DiscordState discord) => MaterialApp(
      home: Scaffold(
        body: DeckView(
          deck: _deck,
          page: 0,
          editing: false,
          onPress: (_) {},
          onChange: (_) {},
          onPageChanged: (_) {},
          discord: discord,
        ),
      ),
    );

    await tester.pumpWidget(host(const DiscordState(ready: true)));
    expect(find.byIcon(Icons.mic_rounded), findsOneWidget);
    expect(find.byIcon(Icons.mic_off_rounded), findsNothing);

    await tester.pumpWidget(
      host(const DiscordState(ready: true, muted: true, deafened: true)),
    );
    expect(find.byIcon(Icons.mic_off_rounded), findsOneWidget);
    expect(find.byIcon(Icons.headset_off_rounded), findsOneWidget);
  });

  testWidgets('the editor keeps a Discord button a Discord button', (
    tester,
  ) async {
    ButtonEdit? edit;
    await tester.pumpWidget(
      MaterialApp(
        home: Builder(
          builder: (context) => TextButton(
            onPressed: () async => edit = await showDialog<ButtonEdit>(
              context: context,
              builder: (_) => const ButtonEditor(button: _deafen),
            ),
            child: const Text('Open'),
          ),
        ),
      ),
    );
    await tester.tap(find.text('Open'));
    await tester.pumpAndSettle();

    await tester.tap(find.text('Leave voice'));
    await tester.tap(find.text('Save'));
    await tester.pumpAndSettle();

    final saved = (edit! as SaveButton).button;
    expect((saved.action as DiscordAction).command, 'leave');
  });
}
