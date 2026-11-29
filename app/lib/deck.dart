import 'dart:math';
import 'dart:typed_data';

import 'package:crypto/crypto.dart';

/// The media keys the PC can press, and how the app shows them.
const mediaKeys = {
  'playPause': 'Play / Pause',
  'previous': 'Previous',
  'next': 'Next',
  'volumeDown': 'Volume down',
  'volumeUp': 'Volume up',
  'mute': 'Mute',
};

/// The PC readings a stat tile can show, and how the app names them.
const statNames = {
  'cpuLoad': 'CPU load',
  'gpuLoad': 'GPU load',
  'gpuTemp': 'GPU temperature',
  'ramLoad': 'RAM used',
  'cpuTemp': 'CPU temperature',
  'fps': 'FPS of the game in front',
  'speed': 'Sim: speed (km/h)',
  'rpm': 'Sim: RPM',
  'gear': 'Sim: gear',
  'fuel': 'Sim: fuel',
  'lap': 'Sim: lap',
  'position': 'Sim: position',
  'lapTime': 'Sim: lap time',
  'lastLap': 'Sim: last lap',
  'bestLap': 'Sim: best lap',
  'tyreFlTemp': 'Sim: front left tyre',
  'tyreFrTemp': 'Sim: front right tyre',
  'tyreRlTemp': 'Sim: rear left tyre',
  'tyreRrTemp': 'Sim: rear right tyre',
  'delta': 'Sim: delta to best lap',
  'pitLimiter': 'Sim: pit limiter',
  'inPitLane': 'Sim: in the pit lane',
  'flag': 'Sim: flag',
  'laps': 'Sim: race laps',
  'sector': 'Sim: sector',
  'lastSector': 'Sim: last sector',
  'tyreFlPressure': 'Sim: front left pressure',
  'tyreFrPressure': 'Sim: front right pressure',
  'tyreRlPressure': 'Sim: rear left pressure',
  'tyreRrPressure': 'Sim: rear right pressure',
  'fuelPerLap': 'Sim: fuel per lap',
  'lapsOfFuel': 'Sim: laps of fuel left',
  'fuelToFinish': 'Sim: fuel to add to finish',
};

/// How a stat tile shows its reading.
const statStyles = {'number': 'Number', 'gauge': 'Gauge', 'chart': 'Chart'};

/// What a deck button does. The kinds are described in docs/PROTOCOL.md.
sealed class ButtonAction {
  const ButtonAction();

  Map<String, Object> toJson();

  static ButtonAction? fromJson(Object? json) => switch (json) {
    {'kind': 'media', 'media': final String media}
        when mediaKeys.containsKey(media) =>
      MediaAction(media),
    {'kind': 'keys', 'combos': final List<Object?> combos}
        when combos.isNotEmpty && combos.every((combo) => combo is String) =>
      KeysAction(List.unmodifiable(combos.cast<String>())),
    {'kind': 'open', 'target': final String target}
        when target.trim().isNotEmpty =>
      OpenAction(target),
    {'kind': 'stat', 'stat': final String stat, 'style': final String style}
        when statNames.containsKey(stat) && statStyles.containsKey(style) =>
      StatAction(stat, style),
    {'kind': 'music'} => const MusicAction(),
    {'kind': 'clock'} => const ClockAction(),
    {'kind': 'tyres'} => const TyresAction(),
    {'kind': 'mixer'} => const MixerAction(),
    {'kind': 'discord', 'command': final String command}
        when discordCommands.containsKey(command) =>
      DiscordAction(command),
    {'kind': 'outputs'} => const OutputsAction(),
    {'kind': 'photos', 'pictures': final List<Object?> pictures}
        when pictures.every((id) => id is String) =>
      PhotosAction(List.unmodifiable(pictures.cast<String>())),
    {'kind': 'folder', 'buttons': final List<Object?> buttons} =>
      switch (_readAll(buttons, DeckButton.fromJson)) {
        final List<DeckButton> read
            when read.every((button) => button.action is! FolderAction) =>
          FolderAction(read),
        _ => null,
      },
    _ => null,
  };
}

/// A media key, one of [mediaKeys].
final class MediaAction extends ButtonAction {
  const MediaAction(this.media);

  final String media;

  @override
  Map<String, Object> toJson() => {'kind': 'media', 'media': media};
}

/// Key combos pressed one after another, like ['Ctrl+C', 'Alt+Tab'].
final class KeysAction extends ButtonAction {
  const KeysAction(this.combos);

  final List<String> combos;

  @override
  Map<String, Object> toJson() => {'kind': 'keys', 'combos': combos};
}

/// Opens an app, file, folder or link on the PC.
final class OpenAction extends ButtonAction {
  const OpenAction(this.target);

  final String target;

  @override
  Map<String, Object> toJson() => {'kind': 'open', 'target': target};
}

/// A tile that shows a PC reading, one of [statNames], in one of
/// [statStyles]. Tapping it does nothing.
/// A tile with the song playing on the PC, its cover and controls.
final class MusicAction extends ButtonAction {
  const MusicAction();

  @override
  Map<String, Object> toJson() => {'kind': 'music'};
}

/// A tile with the time, which PC this is, and its CPU temperature and FPS.
final class ClockAction extends ButtonAction {
  const ClockAction();

  @override
  Map<String, Object> toJson() => {'kind': 'clock'};
}

/// A tile with the sim car's four tyres, colored by temperature, with their
/// pressures.
final class TyresAction extends ButtonAction {
  const TyresAction();

  @override
  Map<String, Object> toJson() => {'kind': 'tyres'};
}

/// A tile with a volume slider and mute for each app making sound on the PC.
final class MixerAction extends ButtonAction {
  const MixerAction();

  @override
  Map<String, Object> toJson() => {'kind': 'mixer'};
}

/// What a Discord button can do, by the name saved in the deck.
const discordCommands = {
  'mute': 'Discord mute',
  'deafen': 'Discord deafen',
  'leave': 'Leave voice',
};

/// A Discord button: mute and deafen switch on and off and light up while
/// on, leave leaves the voice channel.
final class DiscordAction extends ButtonAction {
  const DiscordAction(this.command);

  final String command;

  @override
  Map<String, Object> toJson() => {'kind': 'discord', 'command': command};
}

/// A tile with the PC's speakers and headsets: a tap picks the one that plays.
final class OutputsAction extends ButtonAction {
  const OutputsAction();

  @override
  Map<String, Object> toJson() => {'kind': 'outputs'};
}

/// A tile that shows [pictures] in turn, like a photo frame.
final class PhotosAction extends ButtonAction {
  const PhotosAction(this.pictures);

  final List<String> pictures;

  @override
  Map<String, Object> toJson() => {'kind': 'photos', 'pictures': pictures};
}

/// A button that opens more buttons on the phone, with a way back. Folders
/// don't hold folders.
final class FolderAction extends ButtonAction {
  const FolderAction(this.buttons);

  final List<DeckButton> buttons;

  @override
  Map<String, Object> toJson() => {
    'kind': 'folder',
    'buttons': [for (final button in buttons) button.toJson()],
  };
}

final class StatAction extends ButtonAction {
  const StatAction(this.stat, this.style);

  final String stat;
  final String style;

  @override
  Map<String, Object> toJson() => {
    'kind': 'stat',
    'stat': stat,
    'style': style,
  };
}

/// A button on a page. [icon] names one of the app's icons and [color] one of
/// its colors; left null, the app picks both from what the button does.
/// [size] is one of [buttonSizes], [style] one of [buttonStyles] and [show]
/// one of [buttonShows]; null means the first choice in each.
class DeckButton {
  const DeckButton({
    required this.id,
    required this.label,
    required this.action,
    this.icon,
    this.color,
    this.size,
    this.style,
    this.show,
    this.image,
    this.x,
    this.y,
    this.w,
    this.h,
    this.left,
    this.top,
    this.width,
    this.height,
  });

  final String id;
  final String label;
  final ButtonAction action;
  final String? icon;
  final String? color;
  final String? size;
  final String? style;
  final String? show;

  /// The id of the button's own picture on the PC (see [pictureId]).
  final String? image;

  /// The cell of the button's top left corner, when placed by hand.
  final int? x;
  final int? y;

  /// The button's size in cells, when sized by hand (see [span]).
  final int? w;
  final int? h;

  /// Where the button sits and how big it is in eighths of a cell, when
  /// placed or sized by hand (see [fine]).
  final int? left;
  final int? top;
  final int? width;
  final int? height;

  /// The button's size in whole cells (wide, tall), from its shape or cells.
  (int, int) get span {
    final shape = shapeSpans[size];
    return (w ?? shape?.$1 ?? 1, h ?? shape?.$2 ?? 1);
  }

  /// Where the button sits (null when the grid picks) and its size, in
  /// eighths of a cell. Places saved in whole cells read the same way.
  ({int? left, int? top, int width, int height}) get fine {
    final (wide, tall) = span;
    return (
      left:
          left ??
          switch (x) {
            final x? => x * eighths,
            null => null,
          },
      top:
          top ??
          switch (y) {
            final y? => y * eighths,
            null => null,
          },
      width: width ?? wide * eighths,
      height: height ?? tall * eighths,
    );
  }

  Map<String, Object> toJson() => {
    'id': id,
    'label': label,
    'action': action.toJson(),
    'icon': ?icon,
    'color': ?color,
    'size': ?size,
    'style': ?style,
    'show': ?show,
    'image': ?image,
    'x': ?x,
    'y': ?y,
    'w': ?w,
    'h': ?h,
    'left': ?left,
    'top': ?top,
    'width': ?width,
    'height': ?height,
  };

  DeckButton _withAction(ButtonAction action) => _copy(action: action);

  /// A copy; a new [place] replaces any place in whole cells.
  DeckButton _copy({String? id, ButtonAction? action, FinePlace? place}) =>
      DeckButton(
        id: id ?? this.id,
        label: label,
        action: action ?? this.action,
        x: place == null ? x : null,
        y: place == null ? y : null,
        w: place == null ? w : null,
        h: place == null ? h : null,
        left: place?.left ?? left,
        top: place?.top ?? top,
        width: place?.width ?? width,
        height: place?.height ?? height,
        icon: icon,
        color: color,
        size: size,
        style: style,
        show: show,
        image: image,
      );

  static DeckButton? fromJson(Object? json) {
    if (json
        case final Map<String, Object?> map &&
            {
              'id': final String id,
              'label': final String label,
              'action': final Object? action,
            }) {
      if (ButtonAction.fromJson(action) case final ButtonAction read) {
        return DeckButton(
          id: id,
          label: label,
          action: read,
          icon: _text(map['icon']),
          color: _text(map['color']),
          size: _text(map['size']),
          style: _text(map['style']),
          show: _text(map['show']),
          image: _text(map['image']),
          x: _whole(map['x']),
          y: _whole(map['y']),
          w: _whole(map['w']),
          h: _whole(map['h']),
          left: _whole(map['left']),
          top: _whole(map['top']),
          width: _whole(map['width']),
          height: _whole(map['height']),
        );
      }
    }
    return null;
  }
}

/// A page of buttons. [size] is one of [pageSizes] (null: medium), [icon]
/// its icon in the page rail, and [background] one of the button colors.
class DeckPage {
  const DeckPage({
    required this.name,
    required this.buttons,
    this.size,
    this.icon,
    this.background,
    this.wallpaper,
  });

  final String name;
  final List<DeckButton> buttons;
  final String? size;
  final String? icon;
  final String? background;

  /// The id of a picture behind the page's buttons (see [pictureId]).
  final String? wallpaper;

  Map<String, Object> toJson() => {
    'name': name,
    'buttons': [for (final button in buttons) button.toJson()],
    'size': ?size,
    'icon': ?icon,
    'background': ?background,
    'wallpaper': ?wallpaper,
  };

  static DeckPage? fromJson(Object? json) {
    if (json
        case final Map<String, Object?> map &&
            {
              'name': final String name,
              'buttons': final List<Object?> buttons,
            }) {
      if (_readAll(buttons, DeckButton.fromJson)
          case final List<DeckButton> read) {
        return DeckPage(
          name: name,
          buttons: read,
          size: _text(map['size']),
          icon: _text(map['icon']),
          background: _text(map['background']),
          wallpaper: _text(map['wallpaper']),
        );
      }
    }
    return null;
  }

  DeckPage _withButtons(List<DeckButton> buttons) => DeckPage(
    name: name,
    buttons: List.unmodifiable(buttons),
    size: size,
    icon: icon,
    background: background,
    wallpaper: wallpaper,
  );
}

/// Button shapes: one place, two wide, two tall, or two by two.
const buttonSizes = {
  null: 'Normal',
  'wide': 'Wide',
  'tall': 'Tall',
  'big': 'Big',
  'wider': 'Wider',
  'huge': 'Huge',
};

/// Button styles: a soft tint, a solid color, or only an outline.
const buttonStyles = {null: 'Tinted', 'solid': 'Solid', 'outline': 'Outline'};

/// What a button shows: its icon and name, only the icon, or only the name.
const buttonShows = {
  null: 'Icon and name',
  'icon': 'Icon only',
  'name': 'Name only',
};

/// How big a page's buttons are.
const pageSizes = {
  'small': 'Small',
  null: 'Medium',
  'large': 'Large',
  'huge': 'Huge',
};

String? _text(Object? value) => value is String ? value : null;

int? _whole(Object? value) => value is int ? value : null;

/// Fine places and sizes count in eighths of a cell, like on the PC.
const eighths = 8;

/// Where a button sits and how big it is, in eighths of a cell.
typedef FinePlace = ({int left, int top, int width, int height});

/// The size in cells (wide, tall) of each shape name.
const shapeSpans = {
  'wide': (2, 1),
  'tall': (1, 2),
  'big': (2, 2),
  'wider': (3, 1),
  'huge': (3, 2),
};

/// The pages of buttons the PC keeps. Each edit returns a new deck, which the
/// app sends to the PC to check and save.
class Deck {
  const Deck(this.pages);

  final List<DeckPage> pages;

  Map<String, Object> toJson() => {
    'pages': [for (final page in pages) page.toJson()],
  };

  static Deck? fromJson(Object? json) {
    if (json case {'pages': final List<Object?> pages} when pages.isNotEmpty) {
      if (_readAll(pages, DeckPage.fromJson) case final List<DeckPage> read) {
        return Deck(read);
      }
    }
    return null;
  }

  /// The button with [id], on a page or inside a folder.
  DeckButton? find(String id) {
    for (final page in pages) {
      for (final button in page.buttons) {
        if (button.id == id) return button;
        if (button.action case FolderAction(:final buttons)) {
          for (final inside in buttons) {
            if (inside.id == id) return inside;
          }
        }
      }
    }
    return null;
  }

  /// Puts [button] in place of the button with the same id, on a page or in a
  /// folder, or at the end of page [page] when it is new.
  Deck withButton(int page, DeckButton button) {
    if (find(button.id) == null) {
      return _editPage(page, (p) => p._withButtons([...p.buttons, button]));
    }
    return _editLists(
      (list) => [for (final b in list) b.id == button.id ? button : b],
    );
  }

  /// Adds a new [button] at the end of the folder with the id [folder].
  Deck withButtonInFolder(String folder, DeckButton button) => _editLists(
    (list) => [
      for (final b in list)
        if (b.action case FolderAction(:final buttons) when b.id == folder)
          b._withAction(FolderAction(List.unmodifiable([...buttons, button])))
        else
          b,
    ],
  );

  /// Deletes a button, on a page or in a folder.
  Deck withoutButton(String id) => _editLists(
    (list) => [
      for (final b in list)
        if (b.id != id) b,
    ],
  );

  /// Moves a button [by] places within its page or folder, stopping at either
  /// end.
  Deck movedButton(String id, int by) => _editLists((list) {
    final from = list.indexWhere((b) => b.id == id);
    if (from < 0) return list;
    final to = (from + by).clamp(0, list.length - 1);
    return [...list]
      ..removeAt(from)
      ..insert(to, list[from]);
  });

  Deck withPage(String name) => Deck(
    List.unmodifiable([...pages, DeckPage(name: name, buttons: const [])]),
  );

  /// Changes a page's name and look, keeping its buttons.
  Deck changedPage(
    int page, {
    required String name,
    String? size,
    String? icon,
    String? background,
    String? wallpaper,
  }) => _editPage(
    page,
    (p) => DeckPage(
      name: name,
      buttons: p.buttons,
      size: size,
      icon: icon,
      background: background,
      wallpaper: wallpaper,
    ),
  );

  /// Puts buttons where [places] say, by id, on pages and in folders.
  Deck withPlaces(Map<String, FinePlace> places) => _editLists(
    (list) => [
      for (final b in list)
        if (places[b.id] case final place?) b._copy(place: place) else b,
    ],
  );

  /// Adds a Racing page laid out for a tablet: gear, speed, revs, delta and
  /// position on top, then tyres, fuel and lap times, then the flag, pit
  /// limiter and race keys. Its keys use Assetto Corsa's known defaults (ABS
  /// Ctrl+A, traction control Ctrl+T, cameras F1); change them in edit mode.
  Deck withRacingPage() {
    DeckButton tile(
      String label,
      ButtonAction action,
      int x,
      int y, [
      int w = 1,
      int h = 1,
    ]) => DeckButton(
      id: newButtonId(),
      label: label,
      action: action,
      left: x * eighths,
      top: y * eighths,
      width: w == 1 ? null : w * eighths,
      height: h == 1 ? null : h * eighths,
    );
    final racing = DeckPage(
      name: 'Racing',
      icon: 'sports_motorsports',
      buttons: List.unmodifiable([
        tile('Gear', const StatAction('gear', 'number'), 0, 0),
        tile('Speed', const StatAction('speed', 'number'), 1, 0),
        tile('RPM', const StatAction('rpm', 'gauge'), 2, 0),
        tile('Delta', const StatAction('delta', 'number'), 3, 0, 2),
        tile('Position', const StatAction('position', 'number'), 5, 0),
        tile('Tyres', const TyresAction(), 0, 1, 2, 2),
        tile('Laps of fuel', const StatAction('lapsOfFuel', 'number'), 2, 1),
        tile('Fuel to add', const StatAction('fuelToFinish', 'number'), 3, 1),
        tile('Last lap', const StatAction('lastLap', 'number'), 4, 1),
        tile('Best lap', const StatAction('bestLap', 'number'), 5, 1),
        tile('Flag', const StatAction('flag', 'number'), 2, 2),
        tile('Pit limiter', const StatAction('pitLimiter', 'number'), 3, 2),
        tile('Lap', const StatAction('lap', 'number'), 4, 2),
        tile('Sector', const StatAction('sector', 'number'), 5, 2),
        tile('ABS', const KeysAction(['Ctrl+A']), 0, 3),
        tile('Traction control', const KeysAction(['Ctrl+T']), 1, 3),
        tile('Camera', const KeysAction(['F1']), 2, 3),
      ]),
    );
    return Deck(List.unmodifiable([...pages, racing]));
  }

  /// Puts a wide music tile and a clock at the start of the first page,
  /// unless the deck has them already.
  Deck withHomeWidgets() {
    bool has<T extends ButtonAction>() =>
        pages.any((page) => page.buttons.any((button) => button.action is T));
    return _editPage(
      0,
      (page) => page._withButtons([
        if (!has<MusicAction>())
          DeckButton(
            id: newButtonId(),
            label: 'Music',
            action: const MusicAction(),
            size: 'wider',
          ),
        if (!has<ClockAction>())
          DeckButton(
            id: newButtonId(),
            label: 'Clock',
            action: const ClockAction(),
          ),
        ...page.buttons,
      ]),
    );
  }

  /// Adds a page from a backup at the end, with new button ids, so they can't
  /// clash with this deck's.
  Deck withImportedPage(DeckPage page) {
    DeckButton fresh(DeckButton button) => button._copy(
      id: newButtonId(),
      action: switch (button.action) {
        FolderAction(:final buttons) => FolderAction(
          List.unmodifiable(buttons.map(fresh)),
        ),
        final other => other,
      },
    );
    return Deck(
      List.unmodifiable([
        ...pages,
        page._withButtons([for (final button in page.buttons) fresh(button)]),
      ]),
    );
  }

  /// Every picture the deck uses, on buttons, in folders and behind pages.
  Set<String> get pictureIds => {
    for (final page in pages) ...[
      ?page.wallpaper,
      for (final button in page.buttons) ...[
        ..._pictures(button),
        if (button.action case FolderAction(:final buttons))
          for (final inside in buttons) ..._pictures(inside),
      ],
    ],
  };

  Deck withoutPage(int page) => Deck(
    List.unmodifiable([
      for (final (index, p) in pages.indexed)
        if (index != page) p,
    ]),
  );

  Deck _editPage(int page, DeckPage Function(DeckPage) edit) => Deck(
    List.unmodifiable([
      for (final (index, p) in pages.indexed) index == page ? edit(p) : p,
    ]),
  );

  Deck _editPages(DeckPage Function(DeckPage) edit) =>
      Deck(List.unmodifiable([for (final p in pages) edit(p)]));

  /// Applies [edit] to every page's buttons and every folder's buttons.
  Deck _editLists(List<DeckButton> Function(List<DeckButton>) edit) =>
      _editPages(
        (p) => p._withButtons([
          for (final b in edit(p.buttons))
            if (b.action case FolderAction(:final buttons))
              b._withAction(FolderAction(List.unmodifiable(edit(buttons))))
            else
              b,
        ]),
      );
}

/// Reads every item, or returns null when any of them can't be read.
List<T>? _readAll<T>(List<Object?> items, T? Function(Object?) read) {
  final result = <T>[];
  for (final item in items) {
    final value = read(item);
    if (value == null) return null;
    result.add(value);
  }
  return List.unmodifiable(result);
}

final _random = Random.secure();

/// The pictures one button shows: its own, or a photo tile's.
Iterable<String> _pictures(DeckButton button) => [
  ?button.image,
  if (button.action case PhotosAction(:final pictures)) ...pictures,
];

/// A picture's id: the start of its SHA-256, the same as the PC names it.
String pictureId(Uint8List bytes) =>
    sha256.convert(bytes).toString().substring(0, 16);

/// A random id for a new button.
String newButtonId() => [
  for (var i = 0; i < 8; i++)
    _random.nextInt(256).toRadixString(16).padLeft(2, '0'),
].join();

/// The name a button gets when its label is left empty: what it does, like
/// "Next", "Gear" or "acs.exe". At most 40 characters, like any label.
String autoLabel(ButtonAction action) {
  final name = switch (action) {
    MediaAction(:final media) => mediaKeys[media] ?? media,
    KeysAction(:final combos) => combos.join(', '),
    OpenAction(:final target) => _openName(target),
    FolderAction() => 'Folder',
    MusicAction() => 'Music',
    ClockAction() => 'Clock',
    PhotosAction() => 'Photos',
    TyresAction() => 'Tyres',
    MixerAction() => 'Volume mixer',
    OutputsAction() => 'Sound output',
    DiscordAction(:final command) => discordCommands[command] ?? command,
    StatAction(:final stat) => _capitalized(
      (statNames[stat] ?? stat).replaceFirst('Sim: ', ''),
    ),
  };
  return name.length <= 40 ? name : name.substring(0, 40);
}

String _capitalized(String text) =>
    text.isEmpty ? text : text[0].toUpperCase() + text.substring(1);

/// A website's host, or the last part of a file or folder path.
String _openName(String target) {
  final uri = Uri.tryParse(target);
  if (uri != null && uri.hasScheme && uri.host.isNotEmpty) return uri.host;
  final parts = target.split(RegExp(r'[\\/]')).where((part) => part.isNotEmpty);
  return parts.isEmpty ? target : parts.last;
}
