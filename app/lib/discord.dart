/// Discord on the PC: whether DeskPilot is linked to it, and your mute and
/// deafen, which light up the Discord buttons.
class DiscordState {
  const DiscordState({
    required this.ready,
    this.muted = false,
    this.deafened = false,
  });

  final bool ready;
  final bool muted;
  final bool deafened;

  /// Reads the PC's `discord` message.
  static DiscordState? fromJson(Object? json) => switch (json) {
    {'status': final String status} => DiscordState(
      ready: status == 'ready',
      muted: (json as Map<String, Object?>)['muted'] == true,
      deafened: json['deafened'] == true,
    ),
    _ => null,
  };
}
