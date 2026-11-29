import 'dart:async';
import 'dart:convert';
import 'dart:typed_data';

import 'package:deskpilot/look.dart';
import 'package:deskpilot/music_library.dart';
import 'package:flutter/material.dart';

/// The song the PC is playing. Times are in seconds. [cover] is the album
/// art; the PC sends each picture once, and later messages only carry its
/// [coverId] (see [withCoverFrom]). [canShuffle], [repeat] and [coverUrl]
/// are only there for YouTube Music with the DeskPilot extension.
class NowPlaying {
  const NowPlaying({
    required this.title,
    required this.artist,
    required this.app,
    required this.playing,
    required this.receivedAt,
    this.position,
    this.duration,
    this.coverId,
    this.cover,
    this.canSeek = false,
    this.canShuffle = false,
    this.repeat,
    this.coverUrl,
  });

  final String title;
  final String artist;
  final String app;
  final bool playing;
  final DateTime receivedAt;
  final double? position;
  final double? duration;
  final String? coverId;
  final Uint8List? cover;

  /// Dragging the progress bar moves the song.
  final bool canSeek;
  final bool canShuffle;

  /// off, all or one; null when the app can't repeat from here.
  final String? repeat;

  /// A sharper cover than [cover], loaded from YouTube. Windows only gets a
  /// small copy of it from the browser.
  final String? coverUrl;

  /// Reads the PC's `media` message. Null when nothing is playing.
  static NowPlaying? fromJson(Object? json, DateTime receivedAt) {
    if (json
        case {
          'title': final String title,
          'artist': final String artist,
          'app': final String app,
          'playing': final bool playing,
        }
        when title.isNotEmpty) {
      final map = json as Map<String, Object?>;
      return NowPlaying(
        title: title,
        artist: artist,
        app: app,
        playing: playing,
        receivedAt: receivedAt,
        position: _number(map['position']),
        duration: _number(map['duration']),
        coverId: switch (map['coverId']) {
          final String id => id,
          _ => null,
        },
        cover: _picture(map['cover']),
        canSeek: map['canSeek'] == true,
        canShuffle: map['canShuffle'] == true,
        repeat: switch (map['repeat']) {
          final String mode when repeatModes.contains(mode) => mode,
          _ => null,
        },
        coverUrl: switch (map['coverUrl']) {
          final String url when url.startsWith('https://') => url,
          _ => null,
        },
      );
    }
    return null;
  }

  /// Repeat's modes, in the order its button steps through them.
  static const repeatModes = ['off', 'all', 'one'];

  /// This song with [previous]'s picture when the PC left it out because the
  /// phone already has it.
  NowPlaying withCoverFrom(NowPlaying? previous) =>
      cover != null || coverId == null || previous?.coverId != coverId
      ? this
      : NowPlaying(
          title: title,
          artist: artist,
          app: app,
          playing: playing,
          receivedAt: receivedAt,
          position: position,
          duration: duration,
          coverId: coverId,
          cover: previous?.cover,
          canSeek: canSeek,
          canShuffle: canShuffle,
          repeat: repeat,
          coverUrl: coverUrl,
        );

  /// Where the song is at [now]: it moves on while playing, up to its end.
  double? positionAt(DateTime now) {
    final (at, end) = (position, duration);
    if (at == null || end == null) return null;
    final moved = playing
        ? now.difference(receivedAt).inMilliseconds / 1000
        : 0.0;
    return (at + moved).clamp(0, end).toDouble();
  }
}

double? _number(Object? value) => value is num ? value.toDouble() : null;

Uint8List? _picture(Object? base64) {
  if (base64 is! String) return null;
  try {
    return base64Decode(base64);
  } on FormatException {
    return null;
  }
}

/// 3:07, for song times.
String _clock(double seconds) {
  final whole = seconds.floor();
  return '${whole ~/ 60}:${(whole % 60).toString().padLeft(2, '0')}';
}

/// The music card: cover art, title, artist, progress and controls, laid
/// out for its tile: a row when wide, the cover with a play button when
/// small. Without [media] it says nothing is playing. The buttons are off
/// while [onKey] is null (the PC isn't connected, or the deck is being edited).
/// Seeking, shuffle, repeat and the [library] of songs and playlists show when
/// the app playing allows them and [onMusic] is set.
class NowPlayingCard extends StatelessWidget {
  const NowPlayingCard({
    super.key,
    required this.media,
    required this.onKey,
    this.library,
    this.onMusic,
  });

  final NowPlaying? media;
  final ValueChanged<String>? onKey;
  final MusicLibrary? library;
  final ValueChanged<MusicCommand>? onMusic;

  @override
  Widget build(BuildContext context) {
    final look = DeckLook.of(context);
    // The card takes a little of the theme's accent color.
    final tint = Color.alphaBlend(
      look.accent.withValues(alpha: 0.10),
      look.card,
    );
    return Container(
      clipBehavior: Clip.antiAlias,
      decoration: BoxDecoration(
        color: tint,
        borderRadius: BorderRadius.circular(look.radius),
        border: Border.all(color: look.cardBorder),
      ),
      child: LayoutBuilder(
        builder: (context, size) => switch (media) {
          null => Center(
            child: Column(
              mainAxisSize: MainAxisSize.min,
              spacing: 6,
              children: [
                Icon(Icons.music_note_rounded, color: look.muted, size: 32),
                Text('Nothing playing', style: TextStyle(color: look.muted)),
              ],
            ),
          ),
          // Tiles sized by hand can be short too: below what the row of text
          // and buttons needs, the cover takes the tile instead.
          final song when size.maxWidth < 300 || size.maxHeight < 140 =>
            _Compact(media: song, onKey: onKey),
          final song => _Wide(
            media: song,
            onKey: onKey,
            library: library,
            onMusic: onKey == null ? null : onMusic,
            tint: tint,
            cover: (size.maxHeight - 24).clamp(56, 180).toDouble(),
            // A one row tile has no room for the "Playing on" line.
            roomy: size.maxHeight >= 200,
          ),
        },
      ),
    );
  }
}

Widget _cover(NowPlaying media) {
  final small = switch (media.cover) {
    final Uint8List cover => Image.memory(
      cover,
      fit: BoxFit.cover,
      gaplessPlayback: true,
      semanticLabel: 'Album cover',
      errorBuilder: (_, _, _) => const _NoCover(),
    ),
    null => const _NoCover(),
  };
  final url = media.coverUrl;
  if (url == null) return small;
  // The sharp cover from YouTube, with the PC's small one until it loads, or
  // when this device can't reach YouTube.
  return Image.network(
    url,
    fit: BoxFit.cover,
    gaplessPlayback: true,
    semanticLabel: 'Album cover',
    frameBuilder: (_, child, frame, _) => frame == null ? small : child,
    errorBuilder: (_, _, _) => small,
  );
}

/// A small tile: the cover fills it, with the title and play button on a
/// dark strip.
class _Compact extends StatelessWidget {
  const _Compact({required this.media, required this.onKey});

  final NowPlaying media;
  final ValueChanged<String>? onKey;

  @override
  Widget build(BuildContext context) {
    final key = onKey;
    return Stack(
      fit: StackFit.expand,
      children: [
        _cover(media),
        Align(
          alignment: Alignment.bottomCenter,
          child: Container(
            color: Colors.black.withValues(alpha: 0.6),
            padding: const EdgeInsets.only(left: 10),
            child: Row(
              children: [
                Expanded(
                  child: Text(
                    media.title,
                    maxLines: 1,
                    overflow: TextOverflow.ellipsis,
                    style: const TextStyle(
                      color: Colors.white,
                      fontSize: 12,
                      fontWeight: FontWeight.w600,
                    ),
                  ),
                ),
                IconButton(
                  tooltip: media.playing ? 'Pause' : 'Play',
                  color: Colors.white,
                  onPressed: key == null ? null : () => key('playPause'),
                  icon: Icon(
                    media.playing
                        ? Icons.pause_rounded
                        : Icons.play_arrow_rounded,
                  ),
                ),
              ],
            ),
          ),
        ),
      ],
    );
  }
}

/// A wide tile: the cover beside the title, artist, progress and controls.
class _Wide extends StatelessWidget {
  const _Wide({
    required this.media,
    required this.onKey,
    required this.library,
    required this.onMusic,
    required this.tint,
    required this.cover,
    required this.roomy,
  });

  final NowPlaying media;
  final ValueChanged<String>? onKey;
  final MusicLibrary? library;
  final ValueChanged<MusicCommand>? onMusic;
  final Color tint;
  final double cover;
  final bool roomy;

  @override
  Widget build(BuildContext context) {
    final look = DeckLook.of(context);
    final soft = Color.lerp(look.muted, look.text, 0.5)!;
    final position = media.positionAt(DateTime.now());
    final duration = media.duration;
    final key = onKey;
    final music = onMusic;
    final repeat = media.repeat;
    final songs = library;
    final seek = media.canSeek && music != null
        ? (double to) => music({'action': 'seek', 'to': to})
        : null;
    return Padding(
      padding: const EdgeInsets.all(12),
      child: Row(
        spacing: 14,
        children: [
          ClipRRect(
            borderRadius: BorderRadius.circular(look.radius * 0.6),
            child: SizedBox.square(dimension: cover, child: _cover(media)),
          ),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              mainAxisAlignment: MainAxisAlignment.center,
              children: [
                if (roomy) ...[
                  Text(
                    'Playing on your PC, ${media.app}',
                    maxLines: 1,
                    overflow: TextOverflow.ellipsis,
                    style: TextStyle(color: look.muted, fontSize: 11),
                  ),
                  const SizedBox(height: 2),
                ],
                Text(
                  media.title,
                  maxLines: 1,
                  overflow: TextOverflow.ellipsis,
                  style: TextStyle(
                    color: look.text,
                    fontSize: 18,
                    fontWeight: FontWeight.w600,
                  ),
                ),
                Text(
                  roomy ? media.artist : '${media.artist}, on ${media.app}',
                  maxLines: 1,
                  overflow: TextOverflow.ellipsis,
                  style: TextStyle(color: soft, fontSize: 13),
                ),
                if (position != null && duration != null && duration > 0) ...[
                  const SizedBox(height: 8),
                  _SeekBar(
                    position: position,
                    duration: duration,
                    onSeek: seek,
                    // The taller bar to drag leaves a one row tile no room
                    // for the times.
                    showTimes: roomy || seek == null,
                  ),
                ],
                FittedBox(
                  fit: BoxFit.scaleDown,
                  alignment: Alignment.centerLeft,
                  child: Row(
                    children: [
                      if (media.canShuffle)
                        IconButton(
                          tooltip: 'Shuffle',
                          visualDensity: VisualDensity.compact,
                          color: soft,
                          onPressed: music == null
                              ? null
                              : () => music({'action': 'shuffle'}),
                          icon: const Icon(Icons.shuffle_rounded),
                        ),
                      IconButton(
                        tooltip: 'Previous',
                        visualDensity: VisualDensity.compact,
                        color: soft,
                        onPressed: key == null ? null : () => key('previous'),
                        icon: const Icon(Icons.skip_previous_rounded),
                      ),
                      IconButton.filled(
                        tooltip: media.playing ? 'Pause' : 'Play',
                        visualDensity: VisualDensity.compact,
                        style: IconButton.styleFrom(
                          backgroundColor: look.text,
                          foregroundColor: tint,
                        ),
                        onPressed: key == null ? null : () => key('playPause'),
                        icon: Icon(
                          media.playing
                              ? Icons.pause_rounded
                              : Icons.play_arrow_rounded,
                        ),
                      ),
                      IconButton(
                        tooltip: 'Next',
                        visualDensity: VisualDensity.compact,
                        color: soft,
                        onPressed: key == null ? null : () => key('next'),
                        icon: const Icon(Icons.skip_next_rounded),
                      ),
                      if (repeat != null)
                        IconButton(
                          tooltip: 'Repeat $repeat',
                          visualDensity: VisualDensity.compact,
                          color: repeat == 'off' ? soft : look.accent,
                          onPressed: music == null
                              ? null
                              : () => music({
                                  'action': 'repeat',
                                  'mode': _nextRepeat(repeat),
                                }),
                          icon: Icon(
                            repeat == 'one'
                                ? Icons.repeat_one_rounded
                                : Icons.repeat_rounded,
                          ),
                        ),
                      if (songs != null && music != null)
                        IconButton(
                          tooltip: 'Up next and playlists',
                          visualDensity: VisualDensity.compact,
                          color: soft,
                          onPressed: () => unawaited(
                            showMusicLibrary(
                              context,
                              library: songs,
                              onMusic: music,
                            ),
                          ),
                          icon: const Icon(Icons.queue_music_rounded),
                        ),
                    ],
                  ),
                ),
              ],
            ),
          ),
        ],
      ),
    );
  }
}

/// Repeat's button steps off, all, one, then off again.
String _nextRepeat(String mode) {
  const modes = NowPlaying.repeatModes;
  return modes[(modes.indexOf(mode) + 1) % modes.length];
}

/// The song's progress. With [onSeek] it's a bar to drag: it follows the
/// finger, and moves the song when let go.
class _SeekBar extends StatefulWidget {
  const _SeekBar({
    required this.position,
    required this.duration,
    required this.onSeek,
    required this.showTimes,
  });

  final double position;
  final double duration;
  final ValueChanged<double>? onSeek;
  final bool showTimes;

  @override
  State<_SeekBar> createState() => _SeekBarState();
}

class _SeekBarState extends State<_SeekBar> {
  // The PC takes a moment to report the new place, so after letting go the
  // bar stays where it was dropped instead of jumping back.
  static const _catchUp = Duration(seconds: 2);

  double? _dragging;
  (double, DateTime)? _dropped;

  double get _shown {
    if (_dragging case final at?) return at;
    if (_dropped case (final at, final droppedAt)
        when DateTime.now().difference(droppedAt) < _catchUp) {
      return at;
    }
    return widget.position;
  }

  @override
  Widget build(BuildContext context) {
    final look = DeckLook.of(context);
    final at = _shown.clamp(0, widget.duration).toDouble();
    final seek = widget.onSeek;
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        if (seek == null)
          ClipRRect(
            borderRadius: BorderRadius.circular(2),
            child: LinearProgressIndicator(
              value: at / widget.duration,
              minHeight: 4,
              color: look.text,
              backgroundColor: look.cardBorder,
            ),
          )
        else
          SizedBox(
            height: 16,
            child: SliderTheme(
              data: SliderTheme.of(context).copyWith(
                trackHeight: 4,
                activeTrackColor: look.text,
                inactiveTrackColor: look.cardBorder,
                thumbColor: look.text,
                overlayColor: look.text.withValues(alpha: 0.12),
                trackShape: const RoundedRectSliderTrackShape(),
                thumbShape: const RoundSliderThumbShape(enabledThumbRadius: 7),
                overlayShape: const RoundSliderOverlayShape(overlayRadius: 14),
              ),
              child: Slider(
                padding: EdgeInsets.zero,
                value: at,
                max: widget.duration,
                semanticFormatterCallback: _clock,
                onChanged: (to) => setState(() => _dragging = to),
                onChangeEnd: (to) {
                  setState(() {
                    _dragging = null;
                    _dropped = (to, DateTime.now());
                  });
                  seek(to);
                },
              ),
            ),
          ),
        if (widget.showTimes) ...[
          const SizedBox(height: 2),
          DefaultTextStyle(
            style: TextStyle(color: look.muted, fontSize: 11),
            child: Row(
              mainAxisAlignment: MainAxisAlignment.spaceBetween,
              children: [Text(_clock(at)), Text(_clock(widget.duration))],
            ),
          ),
        ],
      ],
    );
  }
}

class _NoCover extends StatelessWidget {
  const _NoCover();

  @override
  Widget build(BuildContext context) => const ColoredBox(
    color: Color(0xFF1B2F55),
    child: Icon(Icons.music_note_rounded, size: 40, color: Color(0xFF8FA3C8)),
  );
}
