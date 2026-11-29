import 'package:deskpilot/updates.dart';
import 'package:flutter_test/flutter_test.dart';

Map<String, Object> release(String tag, {String? digest, String? url}) => {
  'tag_name': tag,
  'assets': [
    {
      'name': 'DeskPilot-Setup.exe',
      'browser_download_url': 'https://github.com/M15UK/DeskPilot/x.exe',
      'digest': 'sha256:00',
    },
    {
      'name': 'DeskPilot.apk',
      'browser_download_url':
          url ??
          'https://github.com/M15UK/DeskPilot/releases/download/$tag/DeskPilot.apk',
      'digest': ?digest,
    },
  ],
};

void main() {
  test('finds the app in a newer release', () {
    final update = readRelease(
      release('v0.1.3', digest: 'sha256:abc'),
      '0.1.2',
    );
    expect(update?.tag, 'v0.1.3');
    expect(update?.sha256, 'abc');
    expect(update?.url, endsWith('/v0.1.3/DeskPilot.apk'));
  });

  test('compares versions as numbers, not text', () {
    expect(
      readRelease(release('v0.10.0', digest: 'sha256:a'), '0.9.9'),
      isNotNull,
    );
    expect(
      readRelease(release('v1.0', digest: 'sha256:a'), '0.99.0'),
      isNotNull,
    );
  });

  test('offers nothing for the same or an older version', () {
    expect(readRelease(release('v0.1.2', digest: 'sha256:a'), '0.1.2'), isNull);
    expect(readRelease(release('v0.1.1', digest: 'sha256:a'), '0.1.2'), isNull);
  });

  test('offers nothing it cannot check or that is not from GitHub', () {
    expect(readRelease(release('v0.2.0'), '0.1.2'), isNull);
    expect(
      readRelease(
        release(
          'v0.2.0',
          digest: 'sha256:a',
          url: 'https://evil.example/a.apk',
        ),
        '0.1.2',
      ),
      isNull,
    );
    expect(
      readRelease(release('nightly', digest: 'sha256:a'), '0.1.2'),
      isNull,
    );
    expect(readRelease({'message': 'Not Found'}, '0.1.2'), isNull);
  });
}
