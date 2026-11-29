import 'dart:convert';
import 'dart:io';

import 'package:crypto/crypto.dart';
import 'package:deskpilot/look.dart';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';

/// This app's version, set by the Release workflow from its tag. Empty when
/// built by hand, which never offers updates: Android won't put a release
/// over a build signed on a developer's computer.
const appVersion = String.fromEnvironment('DESKPILOT_VERSION');

const _latest = 'https://api.github.com/repos/M15UK/DeskPilot/releases/latest';
const _apk = 'DeskPilot.apk';
const _install = MethodChannel('deskpilot/update');

/// A newer DeskPilot on GitHub: its tag, and the app's download with the
/// SHA-256 GitHub lists for it.
typedef AppUpdate = ({String tag, String url, String sha256});

/// The app in GitHub's latest release, when it's newer than [current].
AppUpdate? readRelease(Object? json, String current) {
  if (json case {'tag_name': final String tag, 'assets': final List assets}) {
    if (!_newer(tag, current)) return null;
    for (final asset in assets) {
      if (asset
          case {
            'name': _apk,
            'browser_download_url': final String url,
            'digest': final String digest,
          }
          when url.startsWith('https://github.com/') &&
              digest.startsWith('sha256:')) {
        return (tag: tag, url: url, sha256: digest.substring(7));
      }
    }
  }
  return null;
}

/// v0.1.3 is newer than 0.1.2; anything that isn't a version is not.
bool _newer(String tag, String current) {
  List<int>? parts(String version) {
    final numbers = version.replaceFirst('v', '').split('.').map(int.tryParse);
    return numbers.contains(null) ? null : numbers.cast<int>().toList();
  }

  final (a, b) = (parts(tag), parts(current));
  if (a == null || b == null) return false;
  for (var i = 0; i < a.length || i < b.length; i++) {
    final (x, y) = (i < a.length ? a[i] : 0, i < b.length ? b[i] : 0);
    if (x != y) return x > y;
  }
  return false;
}

/// Asks GitHub for a newer app. Null when there's none; throws when GitHub
/// can't be reached.
Future<AppUpdate?> checkForUpdate() async {
  if (appVersion.isEmpty) return null;
  final client = HttpClient()..connectionTimeout = const Duration(seconds: 10);
  try {
    final request = await client.getUrl(Uri.parse(_latest));
    request.headers
      ..set('User-Agent', 'DeskPilot-app')
      ..set('Accept', 'application/vnd.github+json');
    final response = await request.close();
    if (response.statusCode != 200) {
      throw HttpException('GitHub said ${response.statusCode}');
    }
    final body = await response.transform(utf8.decoder).join();
    return readRelease(jsonDecode(body), appVersion);
  } finally {
    client.close();
  }
}

/// Downloads the update, checks it against GitHub's SHA-256 and opens
/// Android's install screen. Returns why it couldn't, or null.
Future<String?> installUpdate(AppUpdate update) async {
  final client = HttpClient()..connectionTimeout = const Duration(seconds: 15);
  try {
    // Android's own cache folder: the one it lets the installer read from.
    final folder = await _install.invokeMethod<String>('folder');
    final file = File('$folder/DeskPilot-${update.tag}.apk');
    final response = await (await client.getUrl(Uri.parse(update.url))).close();
    if (response.statusCode != 200) {
      return "The download didn't work (${response.statusCode}). Try again.";
    }
    await response.pipe(file.openWrite());
    final digest = sha256.convert(await file.readAsBytes()).toString();
    if (digest != update.sha256) {
      await file.delete();
      return "The download doesn't match GitHub's checksum, so it wasn't "
          'installed.';
    }
    await _install.invokeMethod<void>('install', file.path);
    return null;
  } on Exception catch (error) {
    return "The update didn't work: $error";
  } finally {
    client.close();
  }
}

/// The Updates part of Settings: this app's version, and a newer one from
/// GitHub when there is one, installed with a tap.
class UpdatesTile extends StatefulWidget {
  const UpdatesTile({super.key});

  @override
  State<UpdatesTile> createState() => _UpdatesTileState();
}

class _UpdatesTileState extends State<UpdatesTile> {
  bool _busy = false;
  AppUpdate? _update;
  String? _note;

  @override
  void initState() {
    super.initState();
    if (appVersion.isNotEmpty) _check();
  }

  void _show({required bool busy, AppUpdate? update, String? note}) =>
      setState(() {
        _busy = busy;
        _update = update;
        _note = note;
      });

  Future<void> _check() async {
    _show(busy: true, update: _update);
    try {
      final update = await checkForUpdate();
      if (!mounted) return;
      _show(
        busy: false,
        update: update,
        note: update == null ? 'You have the newest version.' : null,
      );
    } on Exception {
      if (!mounted) return;
      _show(
        busy: false,
        note: "Couldn't reach GitHub. Check this device's internet.",
      );
    }
  }

  Future<void> _install(AppUpdate update) async {
    _show(busy: true, update: update, note: 'Downloading ${update.tag}...');
    final problem = await installUpdate(update);
    if (!mounted) return;
    _show(
      busy: false,
      update: update,
      note:
          problem ??
          'Tap Install on the next screen. Android may ask you once to allow '
              'updates from DeskPilot.',
    );
  }

  @override
  Widget build(BuildContext context) {
    if (appVersion.isEmpty) {
      return const ListTile(
        contentPadding: EdgeInsets.zero,
        leading: Icon(Icons.system_update_rounded),
        title: Text('Built by hand'),
        subtitle: Text(
          "This copy can't update itself. The app from DeskPilot's "
          'downloads on GitHub can.',
        ),
      );
    }
    final update = _update;
    return ListTile(
      contentPadding: EdgeInsets.zero,
      leading: const Icon(Icons.system_update_rounded),
      title: Text('DeskPilot $appVersion'),
      subtitle: Text(
        _note ??
            (update == null
                ? 'Checking for updates...'
                : 'DeskPilot ${update.tag} is out.'),
        style: TextStyle(color: DeckLook.of(context).muted),
      ),
      trailing: switch ((_busy, update)) {
        (true, _) => const SizedBox.square(
          dimension: 20,
          child: CircularProgressIndicator(strokeWidth: 2),
        ),
        (false, final update?) => FilledButton(
          onPressed: () => _install(update),
          child: Text('Update to ${update.tag}'),
        ),
        (false, null) => TextButton(
          onPressed: _check,
          child: const Text('Check again'),
        ),
      },
    );
  }
}
