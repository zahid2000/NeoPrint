import 'package:material_ui/material_ui.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:neoprint/core/l10n/app_delegates.dart';
import 'package:neoprint/core/realtime/user_hub_provider.dart';
import 'package:neoprint/core/theme/app_theme.dart';
import 'package:neoprint/features/files/file_download.dart';
import 'package:neoprint/features/files/files_controller.dart';
import 'package:neoprint/features/files/files_screen.dart';
import 'package:neoprint/l10n/app_localizations.dart';

import 'files_screen_test.dart' show ListRepository, file;

/// What the server holds now: the file's newest version, or the upload.
class ContentRepository extends ListRepository {
  ContentRepository(
    super.files, {
    this.mediaType = 'application/pdf',
    this.extension,
  });

  final String mediaType;
  final String? extension;

  @override
  Future<({Uint8List bytes, String mediaType, String? extension})>
  currentContent(String id) async => (
    bytes: Uint8List.fromList([1, 2, 3]),
    mediaType: mediaType,
    extension: extension,
  );
}

class FakeSaver extends FileSaver {
  final saved = <(String, String, int)>[];

  @override
  bool get supported => true;

  @override
  Future<bool> save(String name, String mediaType, Uint8List bytes) async {
    saved.add((name, mediaType, bytes.length));
    return true;
  }
}

Future<FakeSaver> download(WidgetTester tester, ContentRepository files) async {
  final saver = FakeSaver();
  await tester.pumpWidget(
    ProviderScope(
      overrides: [
        filesRepositoryProvider.overrideWithValue(files),
        userHubEventsProvider.overrideWithValue(const Stream.empty()),
        fileSaverProvider.overrideWithValue(saver),
      ],
      child: MaterialApp(
        theme: AppTheme.light(),
        locale: const Locale('az'),
        localizationsDelegates: appLocalizationsDelegates,
        supportedLocales: AppLocalizations.supportedLocales,
        home: const FilesScreen(),
      ),
    ),
  );
  await tester.pumpAndSettle();

  await tester.tap(find.byIcon(Icons.more_vert).first);
  await tester.pumpAndSettle();
  await tester.tap(find.text('Cihaza yüklə'));
  await tester.pumpAndSettle();

  return saver;
}

/// T-429: a file of the account saved onto the phone, where the user chooses;
/// T-519: as it is now, with its edits, not as it was uploaded.
void main() {
  testWidgets('"Cihaza yüklə" saves the file and says so', (tester) async {
    final saver = await download(tester, ContentRepository([file()]));

    expect(saver.saved, [('hesabat.pdf', 'application/pdf', 3)]);
    expect(find.text('Fayl telefona saxlanıldı.'), findsOneWidget);
  });

  testWidgets('an edited file is saved in the format of its newest version', (
    tester,
  ) async {
    // A Word file edited page by page is a PDF now.
    final saver = await download(
      tester,
      ContentRepository(
        [file(name: 'hesabat.docx')],
        mediaType: 'application/pdf',
        extension: 'pdf',
      ),
    );

    expect(saver.saved, [('hesabat.pdf', 'application/pdf', 3)]);
  });

  test('the saved name follows the current format', () {
    expect(savedFileName('hesabat.docx', null), 'hesabat.docx');
    expect(savedFileName('hesabat.docx', 'docx'), 'hesabat.docx');
    expect(savedFileName('hesabat.docx', 'pdf'), 'hesabat.pdf');
    expect(savedFileName('il.hesabat.xlsx', 'pdf'), 'il.hesabat.pdf');
    expect(savedFileName('README', 'txt'), 'README.txt');
    expect(savedFileName('.gizli', 'pdf'), '.gizli.pdf');
  });
}
