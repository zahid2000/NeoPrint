import 'package:flutter/foundation.dart';
import 'package:material_ui/material_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:neoprint/core/l10n/app_delegates.dart';
import 'package:neoprint/core/realtime/user_hub_provider.dart';
import 'package:neoprint/core/theme/app_theme.dart';
import 'package:neoprint/features/files/file_models.dart';
import 'package:neoprint/features/files/files_controller.dart';
import 'package:neoprint/features/layout/layout_launcher.dart';
import 'package:neoprint/features/layout/page_ranges.dart';
import 'package:neoprint/l10n/app_localizations.dart';

import 'files_screen_test.dart' show ListRepository;
import 'flutter_test_config.dart';

UserFile document(String name, int pages) => UserFile.fromJson({
  'id': name,
  'fileName': name,
  'extension': extensionOf(name),
  'source': 'Uploaded',
  'status': 'Ready',
  'sizeBytes': 1536,
  'pageCount': pages,
  'isSensitive': false,
  'createdAt': testNow.toUtc().toIso8601String(),
  'autoDelete': 'Never',
});

/// T-416: a document's pages are chosen one by one, and every page chosen
/// goes into the layout - not only one.
void main() {
  Future<List<LayoutSource>? Function()> pump(
    WidgetTester tester,
    List<UserFile> files, {
    ListRepository? repository,
  }) async {
    tester.view
      ..physicalSize = const Size(400, 1600)
      ..devicePixelRatio = 1;
    addTearDown(tester.view.reset);

    List<LayoutSource>? result;
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          filesRepositoryProvider.overrideWithValue(
            repository ?? ListRepository(files),
          ),
          userHubEventsProvider.overrideWithValue(const Stream.empty()),
        ],
        child: MaterialApp(
          theme: AppTheme.light(),
          locale: const Locale('az'),
          localizationsDelegates: appLocalizationsDelegates,
          supportedLocales: AppLocalizations.supportedLocales,
          home: Builder(
            builder: (context) => TextButton(
              onPressed: () async => result = await Navigator.of(context)
                  .push<List<LayoutSource>>(
                    MaterialPageRoute(
                      builder: (_) => const LayoutSourcesScreen(),
                    ),
                  ),
              child: const Text('open'),
            ),
          ),
        ),
      ),
    );
    await tester.tap(find.text('open'));
    await tester.pumpAndSettle();
    return () => result;
  }

  testWidgets('every page chosen goes in, each one a picture', (tester) async {
    final result = await pump(tester, [document('hesabat.pdf', 5)]);

    await tester.tap(find.text('hesabat.pdf'));
    await tester.pumpAndSettle();
    expect(find.text('Səhifələr · 5 seçilib'), findsOneWidget);

    await tester.tap(find.widgetWithText(FilterChip, '2'));
    await tester.pumpAndSettle();
    expect(find.text('Səhifələr · 4 seçilib'), findsOneWidget);

    await tester.tap(find.text('Davam et'));
    await tester.pumpAndSettle();

    expect(result()!.map((source) => source.page), [1, 3, 4, 5]);
  });

  testWidgets('a long document starts with its first twelve pages; more than '
      'a layout takes is said, and not sent', (tester) async {
    final result = await pump(tester, [document('kitab.pdf', 30)]);

    await tester.tap(find.text('kitab.pdf'));
    await tester.pumpAndSettle();
    expect(find.text('Səhifələr · 12 seçilib'), findsOneWidget);

    await tester.tap(find.widgetWithText(FilterChip, 'Hamısı'));
    await tester.pumpAndSettle();
    expect(find.text('Səhifələr · 30 seçilib'), findsOneWidget);
    expect(find.textContaining('ən çox 24'), findsOneWidget);

    await tester.tap(find.text('Davam et'));
    await tester.pumpAndSettle();
    expect(result(), isNull, reason: 'the button is off');
  });

  // T-517: pages written as a printer's dialog takes them, "1,2,3-7".
  testWidgets('pages and ranges typed choose the chips, the chips write the '
      'field, and a wrong one changes nothing', (tester) async {
    final result = await pump(tester, [document('kitab.pdf', 10)]);

    await tester.tap(find.text('kitab.pdf'));
    await tester.pumpAndSettle();
    final field = find.byKey(const ValueKey('layoutPages-kitab.pdf'));
    expect(
      tester.widget<TextField>(field).controller!.text,
      '1-10',
      reason: 'the ten pages chosen at first',
    );

    await tester.enterText(field, '1,2, 5-7');
    await tester.pumpAndSettle();
    expect(find.text('Səhifələr · 5 seçilib'), findsOneWidget);

    await tester.tap(find.widgetWithText(FilterChip, '9'));
    await tester.pumpAndSettle();
    expect(tester.widget<TextField>(field).controller!.text, '1-2,5-7,9');

    await tester.enterText(field, '3-12');
    await tester.pumpAndSettle();
    expect(find.textContaining('sənəddə 10 səhifə var'), findsOneWidget);
    expect(find.text('Səhifələr · 6 seçilib'), findsOneWidget);

    await tester.tap(find.text('Davam et'));
    await tester.pumpAndSettle();
    expect(result()!.map((source) => source.page), [1, 2, 5, 6, 7, 9]);
  });

  // T-518: the keyboard has "," and "-", only those go in, and a range half
  // typed is not called wrong.
  testWidgets('the pages field takes digits, commas and dashes, and waits for '
      'a range being typed', (tester) async {
    await pump(tester, [document('kitab.pdf', 10)]);
    await tester.tap(find.text('kitab.pdf'));
    await tester.pumpAndSettle();
    final field = find.byKey(const ValueKey('layoutPages-kitab.pdf'));

    final keyboard = tester.widget<TextField>(field).keyboardType;
    expect(keyboard, pageRangeKeyboard());
    expect(keyboard, isNot(TextInputType.datetime), reason: 'no comma there');
    debugDefaultTargetPlatformOverride = TargetPlatform.iOS;
    expect(pageRangeKeyboard(), TextInputType.datetime);
    debugDefaultTargetPlatformOverride = null;

    await tester.enterText(field, '2,4-');
    await tester.pumpAndSettle();
    expect(find.textContaining('sənəddə 10 səhifə var'), findsNothing);
    expect(find.text('Səhifələr · 10 seçilib'), findsOneWidget);

    await tester.enterText(field, '2,4-6');
    await tester.pumpAndSettle();
    expect(find.text('Səhifələr · 4 seçilib'), findsOneWidget);

    await tester.enterText(field, 'a2 b3');
    await tester.pumpAndSettle();
    expect(tester.widget<TextField>(field).controller!.text, '2 3');
    expect(find.text('Səhifələr · 2 seçilib'), findsOneWidget);
  });

  test('page ranges are read and written as a printer dialog does', () {
    expect(parsePageRanges('1,2,3-7', 10), {1, 2, 3, 4, 5, 6, 7});
    expect(parsePageRanges(' 2 – 4 , 9 ', 10), {2, 3, 4, 9});
    expect(parsePageRanges('7-3', 10), isNull);
    expect(parsePageRanges('0', 10), isNull);
    expect(parsePageRanges('11', 10), isNull);
    expect(parsePageRanges('1-', 10), isNull);
    expect(parsePageRanges('', 10), isNull);
    expect(parsePageRanges(',', 10), isNull);
    expect(parsePageRanges('1a', 10), isNull);
    // T-518: what a keyboard without a comma or a hyphen gives reads alike.
    expect(parsePageRanges('1,,2,', 10), {1, 2});
    expect(parsePageRanges('1 3 5-7', 10), {1, 3, 5, 6, 7});
    expect(parsePageRanges('1.3;5', 10), {1, 3, 5});
    expect(parsePageRanges('2 − 4, 6—7, 8‒9', 10), {2, 3, 4, 6, 7, 8, 9});
    expect(isUnfinishedPageRange('1,3-'), isTrue);
    expect(isUnfinishedPageRange('1,3– '), isTrue);
    expect(isUnfinishedPageRange('1,3-5'), isFalse);
    expect(
      '1a,b2-3x'.split('').where(pageRangeCharacters.hasMatch).join(),
      '1,2-3',
    );
    expect(formatPageRanges([5, 1, 2, 3, 9, 10]), '1-3,5,9-10');
    expect(formatPageRanges([4]), '4');
  });

  // T-450: a new file can be uploaded from the layout's file choice, the
  // ways the files tab offers - but not a scan or a layout in a layout.
  testWidgets('a new file is offered from the phone, a cloud app and the '
      'camera', (tester) async {
    await pump(tester, [document('hesabat.pdf', 2)]);

    await tester.tap(find.text('Yeni fayl yüklə'));
    await tester.pumpAndSettle();

    expect(find.text('Fayl seç'), findsOneWidget);
    expect(find.text('Yeni tərtibat'), findsNothing);
    expect(find.text('Buluddan əlavə et'), findsOneWidget);
    expect(find.text('Şəkil çək'), findsOneWidget);
    expect(find.text('Sənəd skanı'), findsNothing);
  });

  testWidgets('with no file ready, a new one can still be uploaded', (
    tester,
  ) async {
    await pump(tester, []);

    expect(find.text('Tərtibat üçün hazır fayl yoxdur'), findsOneWidget);
    expect(find.text('Yeni fayl yüklə'), findsOneWidget);
  });

  // T-460: a plain text file is edited from the layout's file choice too;
  // a PDF is not.
  testWidgets('a plain text file can be edited before it goes into a layout', (
    tester,
  ) async {
    final repository = ListRepository([
      document('hesabat.pdf', 2),
      document('data.json', 1),
    ]);
    await pump(tester, [], repository: repository);

    expect(
      find.byKey(const ValueKey('layoutEditText-hesabat.pdf')),
      findsNothing,
    );
    await tester.tap(find.byKey(const ValueKey('layoutEditText-data.json')));
    await tester.pumpAndSettle();

    expect(find.text('Mətn redaktoru'), findsOneWidget);
    await tester.enterText(
      find.byKey(const ValueKey('textEditorField')),
      '{"ad": "Vəli"}',
    );
    await tester.pump();
    await tester.tap(find.text('Yadda saxla'));
    await tester.pumpAndSettle();

    expect(repository.edits.single, ('data.json', '{"ad": "Vəli"}'));
    expect(find.text('Mətn redaktoru'), findsNothing);
    expect(find.text('Tərtibat üçün fayllar'), findsWidgets);
  });
}
