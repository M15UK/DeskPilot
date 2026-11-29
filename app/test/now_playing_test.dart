import 'dart:convert';

import 'package:deskpilot/agent_connection.dart';
import 'package:deskpilot/music_library.dart';
import 'package:deskpilot/now_playing.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

final _at = DateTime(2026, 11, 23, 21, 42);

NowPlaying song({
  bool playing = true,
  double? position = 30,
  double? duration = 240,
  String? coverId = 'c1',
  List<int>? cover = const [1, 2, 3],
  bool canSeek = false,
  bool canShuffle = false,
  String? repeat,
  String? coverUrl,
}) => NowPlaying.fromJson({
  'title': 'Neon Highway',
  'artist': 'The Midnight Drive',
  'app': 'Spotify',
  'playing': playing,
  'position': ?position,
  'duration': ?duration,
  'coverId': ?coverId,
  if (cover != null) 'cover': base64Encode(cover),
  'canSeek': canSeek,
  'canShuffle': canShuffle,
  'repeat': ?repeat,
  'coverUrl': ?coverUrl,
}, _at)!;

const _library = MusicLibrary(
  queue: [
    QueuedSong(id: 'a', title: 'Hypnotize', artist: 'Biggie', current: true),
    QueuedSong(id: 'b', title: 'Without Me', artist: 'Eminem'),
  ],
  playlists: [MusicPlaylist(id: 'PL1', title: 'Gym')],
);

Widget card(
  NowPlaying media, {
  MusicLibrary? library,
  ValueChanged<MusicCommand>? onMusic,
  double width = 500,
  double height = 300,
}) => MaterialApp(
  home: Scaffold(
    body: Center(
      child: SizedBox(
        width: width,
        height: height,
        child: NowPlayingCard(
          media: media,
          onKey: (_) {},
          library: library,
          onMusic: onMusic,
        ),
      ),
    ),
  ),
);

void main() {
  test('reads the song and its cover from the PC', () {
    final event = readEvent(
      '{"type":"media","media":{"title":"Neon Highway","artist":"The Midnight Drive",'
      '"app":"Spotify","playing":true,"position":30,"duration":240,"coverId":"c1","cover":"AQID"}}',
    );

    final media = (event as MediaChanged).media!;
    expect(media.title, 'Neon Highway');
    expect(media.app, 'Spotify');
    expect(media.cover, [1, 2, 3]);
  });

  test('nothing playing hides the card', () {
    expect((readEvent('{"type":"media"}') as MediaChanged).media, isNull);
  });

  test('a song sent without its cover keeps the picture the phone has', () {
    final paused = song(playing: false, cover: null).withCoverFrom(song());

    expect(paused.cover, [1, 2, 3]);
    expect(
      song(coverId: 'c2', cover: null).withCoverFrom(song()).cover,
      isNull,
    );
  });

  test('a sharp cover from YouTube is kept, only over https', () {
    const sharp = 'https://lh3.googleusercontent.com/abc=w1200-h1200';

    expect(song(coverUrl: sharp).coverUrl, sharp);
    expect(
      song(coverUrl: sharp, cover: null).withCoverFrom(song()).coverUrl,
      sharp,
    );
    expect(song(coverUrl: 'http://example.com/a.jpg').coverUrl, isNull);
    expect(song().coverUrl, isNull);
  });

  testWidgets('the music card shows the small cover while the sharp one '
      'loads, or when it cannot', (tester) async {
    await tester.pumpWidget(
      MaterialApp(
        home: Scaffold(
          body: SizedBox(
            width: 600,
            height: 200,
            child: NowPlayingCard(
              media: song(coverUrl: 'https://example.invalid/cover.jpg'),
              onKey: (_) {},
            ),
          ),
        ),
      ),
    );
    final smallCover = find.byWidgetPredicate(
      (widget) => widget is Image && widget.image is MemoryImage,
    );

    await tester.pump();
    expect(smallCover, findsOneWidget);

    // Tests can't reach the internet, like a device without it.
    await tester.runAsync(
      () => Future<void>.delayed(const Duration(seconds: 1)),
    );
    await tester.pump();
    expect(smallCover, findsOneWidget);
  });

  test('a playing song moves on between messages, a paused one does not', () {
    final later = _at.add(const Duration(seconds: 5));

    expect(song().positionAt(later), 35);
    expect(song(playing: false).positionAt(later), 30);
    expect(song(position: 238).positionAt(later), 240);
    expect(song(duration: null, position: null).positionAt(later), isNull);
  });

  testWidgets('the music card shows the song and presses media keys', (
    tester,
  ) async {
    String? pressed;
    await tester.pumpWidget(
      MaterialApp(
        home: Scaffold(
          body: NowPlayingCard(media: song(), onKey: (key) => pressed = key),
        ),
      ),
    );

    expect(find.text('Neon Highway'), findsOneWidget);
    expect(find.text('The Midnight Drive'), findsOneWidget);
    await tester.tap(find.byTooltip('Next'));
    expect(pressed, 'next');
    await tester.tap(find.byTooltip('Pause'));
    expect(pressed, 'playPause');
  });

  test('reads seek, shuffle and repeat, and keeps them with the cover', () {
    final media = song(canSeek: true, canShuffle: true, repeat: 'one');
    final kept = song(
      canShuffle: true,
      repeat: 'all',
      cover: null,
    ).withCoverFrom(song());

    expect(
      (media.canSeek, media.canShuffle, media.repeat),
      (true, true, 'one'),
    );
    expect((kept.canShuffle, kept.repeat), (true, 'all'));
    expect(kept.cover, [1, 2, 3]);
    expect(song(repeat: 'sometimes').repeat, isNull);
  });

  test('reads the YouTube Music queue and playlists, skipping broken ones', () {
    final event = readEvent(
      jsonEncode({
        'type': 'music',
        'music': {
          'queue': [
            {
              'id': 'a',
              'title': 'Hypnotize',
              'art': 'https://i.ytimg.com/a.jpg',
              'current': true,
            },
            {'id': 'b'},
            {'id': 'c', 'title': 'Without Me', 'art': 'http://x.test/y.jpg'},
            'junk',
          ],
          'playlists': [
            {'id': 'LM', 'title': 'Liked Music'},
          ],
        },
      }),
    );

    final library = (event as MusicChanged).library!;
    expect(
      [for (final s in library.queue) s.title],
      ['Hypnotize', 'Without Me'],
    );
    expect(library.queue.first.current, isTrue);
    expect(library.queue.first.art, 'https://i.ytimg.com/a.jpg');
    expect(library.queue.last.art, isNull);
    expect(library.playlists.single.id, 'LM');
    expect((readEvent('{"type":"music"}') as MusicChanged).library, isNull);
  });

  testWidgets('shuffle and repeat send music commands', (tester) async {
    final sent = <MusicCommand>[];
    await tester.pumpWidget(
      card(song(canShuffle: true, repeat: 'off'), onMusic: sent.add),
    );

    await tester.tap(find.byTooltip('Shuffle'));
    await tester.tap(find.byTooltip('Repeat off'));

    expect(sent, [
      {'action': 'shuffle'},
      {'action': 'repeat', 'mode': 'all'},
    ]);
  });

  testWidgets('an app without them shows only the media keys', (tester) async {
    await tester.pumpWidget(card(song(), onMusic: (_) {}));

    expect(find.byTooltip('Shuffle'), findsNothing);
    expect(find.byTooltip('Repeat off'), findsNothing);
    expect(find.byTooltip('Up next and playlists'), findsNothing);
    expect(find.byType(Slider), findsNothing);
  });

  testWidgets('dragging the progress bar moves the song', (tester) async {
    final sent = <MusicCommand>[];
    await tester.pumpWidget(card(song(canSeek: true), onMusic: sent.add));

    await tester.drag(find.byType(Slider), const Offset(60, 0));
    await tester.pumpAndSettle();

    expect(sent.single['action'], 'seek');
    expect(sent.single['to'] as double, greaterThan(30));
  });

  testWidgets('a one row music tile with every button still fits', (
    tester,
  ) async {
    await tester.pumpWidget(
      card(
        song(canSeek: true, canShuffle: true, repeat: 'all'),
        library: _library,
        onMusic: (_) {},
        width: 420,
        height: 150,
      ),
    );

    expect(tester.takeException(), isNull);
    expect(find.byTooltip('Up next and playlists'), findsOneWidget);
  });

  testWidgets('a short tile shows the cover with a play button instead', (
    tester,
  ) async {
    await tester.pumpWidget(
      card(
        song(canSeek: true, canShuffle: true, repeat: 'all'),
        library: _library,
        onMusic: (_) {},
        width: 420,
        height: 100,
      ),
    );

    expect(tester.takeException(), isNull);
    expect(find.byTooltip('Pause'), findsOneWidget);
    expect(find.byTooltip('Shuffle'), findsNothing);
  });

  testWidgets('the queue sheet plays a song or a playlist', (tester) async {
    final sent = <MusicCommand>[];
    await tester.pumpWidget(
      card(song(canShuffle: true), library: _library, onMusic: sent.add),
    );

    await tester.tap(find.byTooltip('Up next and playlists'));
    await tester.pumpAndSettle();
    expect(find.text('Up next (2)'), findsOneWidget);
    await tester.tap(find.text('Without Me'));
    await tester.pumpAndSettle();
    expect(sent.last, {'action': 'playSong', 'id': 'b'});
    expect(find.text('Up next (2)'), findsNothing, reason: 'the sheet closed');

    await tester.tap(find.byTooltip('Up next and playlists'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Playlists (1)'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Gym'));
    await tester.pumpAndSettle();
    expect(sent.last, {'action': 'playPlaylist', 'id': 'PL1'});
  });
}
