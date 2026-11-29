import 'dart:math';

import 'package:deskpilot/look.dart';
import 'package:flutter/material.dart';

/// A music button for the PC, sent as the `music` message: seek, shuffle,
/// repeat, playSong or playPlaylist (see docs/PROTOCOL.md).
typedef MusicCommand = Map<String, Object>;

/// A song in YouTube Music's queue. [art] is the address of its picture.
class QueuedSong {
  const QueuedSong({
    required this.id,
    required this.title,
    required this.artist,
    this.art,
    this.current = false,
  });

  final String id;
  final String title;
  final String artist;
  final String? art;
  final bool current;
}

/// A playlist in your YouTube Music library.
class MusicPlaylist {
  const MusicPlaylist({required this.id, required this.title, this.art});

  final String id;
  final String title;
  final String? art;
}

/// YouTube Music's queue and your playlists, from the DeskPilot extension in
/// the PC's browser.
class MusicLibrary {
  const MusicLibrary({this.queue = const [], this.playlists = const []});

  final List<QueuedSong> queue;
  final List<MusicPlaylist> playlists;

  /// Reads the PC's `music` message. Null while YouTube Music isn't open.
  static MusicLibrary? fromJson(Object? json) {
    if (json is! Map<String, Object?>) return null;
    return MusicLibrary(
      queue: [
        for (final song in _list(json['queue']))
          if (song case {'id': final String id, 'title': final String title})
            QueuedSong(
              id: id,
              title: title,
              artist: switch (song['artist']) {
                final String artist => artist,
                _ => '',
              },
              art: _art(song['art']),
              current: song['current'] == true,
            ),
      ],
      playlists: [
        for (final playlist in _list(json['playlists']))
          if (playlist case {
            'id': final String id,
            'title': final String title,
          })
            MusicPlaylist(id: id, title: title, art: _art(playlist['art'])),
      ],
    );
  }
}

List<Map<String, Object?>> _list(Object? json) => [
  if (json is List)
    for (final item in json)
      if (item is Map<String, Object?>) item,
];

// Pictures come straight from YouTube, so only https addresses are loaded.
String? _art(Object? url) =>
    url is String && url.startsWith('https://') ? url : null;

/// The queue and your playlists in a sheet: tap a song or a playlist to play it.
Future<void> showMusicLibrary(
  BuildContext context, {
  required MusicLibrary library,
  required ValueChanged<MusicCommand> onMusic,
}) => showModalBottomSheet<void>(
  context: context,
  isScrollControlled: true,
  showDragHandle: true,
  builder: (context) => FractionallySizedBox(
    heightFactor: 0.8,
    child: _LibrarySheet(library: library, onMusic: onMusic),
  ),
);

class _LibrarySheet extends StatelessWidget {
  const _LibrarySheet({required this.library, required this.onMusic});

  static const _rowHeight = 64.0;

  final MusicLibrary library;
  final ValueChanged<MusicCommand> onMusic;

  void _play(BuildContext context, MusicCommand command) {
    onMusic(command);
    Navigator.of(context).pop();
  }

  @override
  Widget build(BuildContext context) {
    final look = DeckLook.of(context);
    final current = library.queue.indexWhere((song) => song.current);
    return DefaultTabController(
      length: 2,
      child: Column(
        children: [
          TabBar(
            tabs: [
              Tab(text: 'Up next (${library.queue.length})'),
              Tab(text: 'Playlists (${library.playlists.length})'),
            ],
          ),
          Expanded(
            child: TabBarView(
              children: [
                if (library.queue.isEmpty)
                  _Empty('The queue is empty.', look: look)
                else
                  ListView(
                    itemExtent: _rowHeight,
                    // Open at the song playing, with the one before it in view.
                    controller: ScrollController(
                      initialScrollOffset: max(0, current - 1) * _rowHeight,
                    ),
                    children: [
                      for (final song in library.queue)
                        ListTile(
                          leading: _Art(song.art),
                          title: Text(
                            song.title,
                            maxLines: 1,
                            overflow: TextOverflow.ellipsis,
                          ),
                          subtitle: Text(
                            song.artist,
                            maxLines: 1,
                            overflow: TextOverflow.ellipsis,
                          ),
                          selected: song.current,
                          selectedColor: look.accent,
                          trailing: song.current
                              ? const Icon(
                                  Icons.graphic_eq_rounded,
                                  semanticLabel: 'Playing now',
                                )
                              : null,
                          onTap: () => _play(context, {
                            'action': 'playSong',
                            'id': song.id,
                          }),
                        ),
                    ],
                  ),
                if (library.playlists.isEmpty)
                  _Empty(
                    'Sign in to YouTube Music in your browser to see your '
                    'playlists here.',
                    look: look,
                  )
                else
                  ListView(
                    itemExtent: _rowHeight,
                    children: [
                      for (final playlist in library.playlists)
                        ListTile(
                          leading: _Art(playlist.art),
                          title: Text(
                            playlist.title,
                            maxLines: 1,
                            overflow: TextOverflow.ellipsis,
                          ),
                          trailing: const Icon(Icons.play_arrow_rounded),
                          onTap: () => _play(context, {
                            'action': 'playPlaylist',
                            'id': playlist.id,
                          }),
                        ),
                    ],
                  ),
              ],
            ),
          ),
        ],
      ),
    );
  }
}

class _Empty extends StatelessWidget {
  const _Empty(this.text, {required this.look});

  final String text;
  final DeckLook look;

  @override
  Widget build(BuildContext context) => Center(
    child: Padding(
      padding: const EdgeInsets.all(24),
      child: Text(
        text,
        textAlign: TextAlign.center,
        style: TextStyle(color: look.muted),
      ),
    ),
  );
}

class _Art extends StatelessWidget {
  const _Art(this.url);

  final String? url;

  @override
  Widget build(BuildContext context) {
    const none = ColoredBox(
      color: Color(0xFF1B2F55),
      child: Icon(Icons.music_note_rounded, color: Color(0xFF8FA3C8)),
    );
    final address = url;
    return ClipRRect(
      borderRadius: BorderRadius.circular(6),
      child: SizedBox.square(
        dimension: 48,
        child: address == null
            ? none
            : Image.network(
                address,
                fit: BoxFit.cover,
                errorBuilder: (_, _, _) => none,
              ),
      ),
    );
  }
}
