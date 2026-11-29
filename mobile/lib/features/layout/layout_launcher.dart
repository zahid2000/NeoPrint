import 'dart:async';
import 'dart:typed_data';
import 'dart:ui' as ui;

import 'package:camera/camera.dart' show XFile;
import 'package:flutter/foundation.dart'
    show TargetPlatform, compute, defaultTargetPlatform;
import 'package:flutter/services.dart' show FilteringTextInputFormatter;
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:image/image.dart' as img;
import 'package:material_ui/material_ui.dart';

import '../../core/features/feature_flags.dart';
import '../../core/network/api_client.dart';
import '../../core/theme/tokens.dart';
import '../../l10n/app_localizations.dart';
import '../../shared/api_error_text.dart';
import '../../shared/widgets/neo_empty_state.dart';
import '../../shared/widgets/neo_primary_button.dart';
import '../files/file_models.dart';
import '../files/file_sources.dart';
import '../files/files_controller.dart';
import '../files/files_repository.dart';
import '../files/files_screen.dart' show UploadCard;
import '../files/office_editor_screen.dart';
import '../files/text_editor_screen.dart';
import 'layout_editing.dart';
import 'layout_editor_screen.dart';
import 'layout_model.dart';
import 'layout_repository.dart';
import 'page_ranges.dart';

/// Formats a layout takes as a picture as they are; anything else is used
/// page by page (plan section 2.11: "PDF səhifələri şəkil kimi").
const layoutImageExtensions = {'jpg', 'jpeg', 'png', 'bmp', 'gif', 'webp'};

/// Whether a file can go into a layout: ready, and not a saved scan
/// (docs/DECISIONS.md 2026-10-05).
bool canUseInLayout(UserFile file) =>
    file.status == FileStatus.ready && !file.editLocked && file.pageCount > 0;

/// One picture for a new layout: an image file, or one page of any file.
final class LayoutSource {
  const LayoutSource(this.file, [this.page]);

  final UserFile file;

  /// One-based; null for an image file used as it is.
  final int? page;

  String get name => page == null ? 'file:${file.id}' : 'file:${file.id}:$page';
}

/// Opens the editor on pictures from the user's files and, when saved,
/// tells the user (plan section 2.11, "Yeni tərtibat" / "Səhifədə yerləşdir").
Future<void> openNewLayout(
  BuildContext context,
  WidgetRef ref,
  List<LayoutSource> sources,
) async {
  final l10n = AppLocalizations.of(context);
  final messenger = ScaffoldMessenger.of(context);
  final navigator = Navigator.of(context, rootNavigator: true);
  final files = ref.read(filesRepositoryProvider);
  final add = _picker(ref);

  final loaded = await _withProgress(
    context,
    () => _loadSources(files, sources),
  );

  if (loaded == null || !context.mounted) {
    return;
  }

  final (images, pictures) = loaded;

  const empty = LayoutProject(marginMm: 10, pages: [LayoutPage([])]);
  // Each picture on a page of its own, as large as fits (T-467); the user
  // gathers them on one page in the editor when that is wanted.
  final project = LayoutEditing.onePerPage(empty, 0, [
    for (final source in sources) pictures[source.name]!,
  ]);

  final saved = await navigator.push<UserFile>(
    MaterialPageRoute(
      fullscreenDialog: true,
      builder: (_) => LayoutEditorScreen(
        initial: project,
        pictures: pictures,
        images: images,
        mode: LayoutEditorMode.newFile,
        title: sources.length == 1 ? _stem(sources.single.file.fileName) : null,
        onAddPictures: add,
      ),
    ),
  );

  if (saved != null) {
    messenger.showSnackBar(SnackBar(content: Text(l10n.layoutSaved)));
  }
}

/// Photos just taken, turned upright and ready to go with a layout
/// (T-473, T-475): named `upload:photo-N.jpg`, each with its width over
/// height. They never become files of their own.
///
/// The camera stores the pixels as the sensor saw them and records the turn
/// in EXIF; the turn is applied here, so the editor, the PDF and the server
/// all see the photo the way it was taken.
Future<LoadedPictures> preparePhotos(List<String> paths) async {
  final images = <String, Uint8List>{};
  final pictures = <String, EditorPicture>{};
  for (final (i, path) in paths.indexed) {
    final upright = await compute(uprightJpeg, await XFile(path).readAsBytes());
    final name = '${uploadPrefix}photo-${i + 1}.jpg';
    images[name] = upright.bytes;
    pictures[name] = EditorPicture(name: name, aspect: upright.aspect);
  }
  return (images, pictures);
}

/// [bytes] as an upright JPEG, with its width over height. Off the UI thread.
({Uint8List bytes, double aspect}) uprightJpeg(Uint8List bytes) {
  final decoded = img.decodeImage(bytes);
  if (decoded == null) {
    throw const FormatException('Not a picture.');
  }
  final upright = img.bakeOrientation(decoded);
  return (
    bytes: img.encodeJpg(upright, quality: 90),
    aspect: upright.width / upright.height,
  );
}

/// "Bir PDF faylı" (T-466, T-473): the photos, a page each, saved as one
/// layout file in a single request - a PDF that prints and opens again in
/// the editor. The photos themselves are never on the list.
Future<void> savePhotosAsPdf(
  BuildContext context,
  WidgetRef ref,
  List<String> paths,
) async {
  final l10n = AppLocalizations.of(context);
  final messenger = ScaffoldMessenger.of(context);
  final layouts = ref.read(layoutRepositoryProvider);

  final saved = await _withProgress(context, () async {
    final (images, pictures) = await preparePhotos(paths);
    final project = LayoutEditing.onePerPage(
      const LayoutProject(marginMm: 10, pages: [LayoutPage([])]),
      0,
      [...pictures.values],
    );
    final now = DateTime.now();
    final name = l10n.photosPdfName(
      '${now.year}-${_two(now.month)}-${_two(now.day)} '
      '${_two(now.hour)}-${_two(now.minute)}',
    );
    return layouts.createWithPhotos(project, name, images);
  }, message: l10n.photosPreparing);
  if (saved == null) {
    return;
  }

  await ref.read(filesControllerProvider.notifier).load();
  messenger.showSnackBar(SnackBar(content: Text(l10n.photosPdfSaved)));
}

/// "Tərtibatda aç" (T-466, T-475): the photos in the layout editor, a page
/// each, straight from the phone. Nothing is uploaded until the layout is
/// saved, and then only the layout is on the list.
Future<void> openPhotosInLayout(
  BuildContext context,
  WidgetRef ref,
  List<String> paths,
) async {
  final l10n = AppLocalizations.of(context);
  final messenger = ScaffoldMessenger.of(context);
  final navigator = Navigator.of(context, rootNavigator: true);

  final loaded = await _withProgress(
    context,
    () => preparePhotos(paths),
    message: l10n.photosPreparing,
  );
  if (loaded == null || !context.mounted) {
    return;
  }

  final (images, pictures) = loaded;
  final project = LayoutEditing.onePerPage(
    const LayoutProject(marginMm: 10, pages: [LayoutPage([])]),
    0,
    [...pictures.values],
  );

  final saved = await navigator.push<UserFile>(
    MaterialPageRoute(
      fullscreenDialog: true,
      builder: (_) => LayoutEditorScreen(
        initial: project,
        pictures: pictures,
        images: images,
        mode: LayoutEditorMode.newFile,
        onAddPictures: _picker(ref),
      ),
    ),
  );

  if (saved != null) {
    messenger.showSnackBar(SnackBar(content: Text(l10n.layoutSaved)));
  }
}

String _two(int value) => value.toString().padLeft(2, '0');

/// Opens a layout file again ("Tərtibatı redaktə et"); a save is a new version.
Future<void> openLayoutFile(
  BuildContext context,
  WidgetRef ref,
  UserFile file,
) async {
  final l10n = AppLocalizations.of(context);
  final messenger = ScaffoldMessenger.of(context);
  final navigator = Navigator.of(context, rootNavigator: true);
  final repository = ref.read(layoutRepositoryProvider);

  final loaded = await _withProgress(context, () async {
    final opened = await repository.open(file.id);
    final images = <String, Uint8List>{
      for (final name in opened.assets)
        name: await repository.asset(file.id, name),
    };
    final pictures = {
      for (final MapEntry(key: name, value: bytes) in images.entries)
        name: EditorPicture(name: name, aspect: await _aspect(bytes)),
    };
    return (opened.project, images, pictures);
  });

  if (loaded == null || !context.mounted) {
    return;
  }

  final (project, images, pictures) = loaded;

  final saved = await navigator.push<UserFile>(
    MaterialPageRoute(
      fullscreenDialog: true,
      builder: (_) => LayoutEditorScreen(
        initial: project,
        pictures: pictures,
        images: images,
        mode: LayoutEditorMode.editFile,
        fileId: file.id,
        title: _stem(file.fileName),
        onAddPictures: _picker(ref),
      ),
    ),
  );

  if (saved != null) {
    messenger.showSnackBar(SnackBar(content: Text(l10n.layoutSaved)));
  }
}

/// The files' pictures: a document's page or an image file, at the
/// editor's size, with each one's width over height.
Future<LoadedPictures> _loadSources(
  FilesRepository files,
  List<LayoutSource> sources,
) async {
  final images = <String, Uint8List>{};
  for (final source in sources) {
    images[source.name] = await files.pageImage(
      source.file.id,
      source.page ?? 1,
      960,
    );
  }
  final pictures = {
    for (final source in sources)
      source.name: EditorPicture(
        name: source.name,
        aspect: await _aspect(images[source.name]!),
      ),
  };
  return (images, pictures);
}

/// The editor's "Fayl əlavə et" (T-409): the same choice of files as a new
/// layout, loaded behind a progress dialog.
Future<LoadedPictures?> Function(BuildContext context) _picker(WidgetRef ref) =>
    (context) async {
      final files = ref.read(filesRepositoryProvider);
      final sources = await Navigator.of(context, rootNavigator: true)
          .push<List<LayoutSource>>(
            MaterialPageRoute(builder: (_) => const LayoutSourcesScreen()),
          );
      if (sources == null || sources.isEmpty || !context.mounted) {
        return null;
      }
      return _withProgress(context, () => _loadSources(files, sources));
    };

/// Runs [load] behind a progress dialog; null, with the reason shown, on failure.
Future<T?> _withProgress<T>(
  BuildContext context,
  Future<T> Function() load, {
  String? message,
}) async {
  final l10n = AppLocalizations.of(context);
  final messenger = ScaffoldMessenger.of(context);
  final navigator = Navigator.of(context, rootNavigator: true);

  showDialog<void>(
    context: context,
    barrierDismissible: false,
    builder: (_) => message == null
        ? const Center(child: CircularProgressIndicator())
        : PopScope(
            canPop: false,
            child: AlertDialog(
              content: Row(
                children: [
                  const CircularProgressIndicator(),
                  const SizedBox(width: Spacing.x4),
                  Expanded(child: Text(message)),
                ],
              ),
            ),
          ),
  );

  try {
    return await load();
  } on ApiException catch (error) {
    messenger.showSnackBar(
      SnackBar(content: Text(l10n.layoutOpenFailed(apiErrorText(l10n, error)))),
    );
    return null;
  } on Exception {
    // A picture the phone could not decode: say so rather than nothing.
    messenger.showSnackBar(
      SnackBar(content: Text(l10n.layoutOpenFailed(l10n.errorServer))),
    );
    return null;
  } finally {
    navigator.pop();
  }
}

/// Width over height of an encoded picture. Through a codec, which the web
/// build has too (ui.ImageDescriptor is not implemented there).
Future<double> _aspect(Uint8List bytes) async {
  final codec = await ui.instantiateImageCodec(bytes);
  final image = (await codec.getNextFrame()).image;
  final aspect = image.width / image.height;
  image.dispose();
  codec.dispose();
  return aspect;
}

String _stem(String fileName) {
  final dot = fileName.lastIndexOf('.');
  return dot <= 0 ? fileName : fileName.substring(0, dot);
}

/// How many pages of a document are chosen at first (T-416).
const layoutDefaultPages = 12;

/// The most pictures one layout takes from the files at a time (T-416): a
/// sheet with more is too small to see, and each one is loaded.
const layoutMaxSources = 24;

/// "Yeni tərtibat": choose the files - and for a document, its pages - that
/// go into a new layout. Every page chosen is a picture of its own (T-416).
/// A new file can be uploaded from here - the phone, a cloud app, the
/// camera - as on the files tab; it is chosen once it is ready (T-450).
class LayoutSourcesScreen extends ConsumerStatefulWidget {
  const LayoutSourcesScreen({super.key});

  @override
  ConsumerState<LayoutSourcesScreen> createState() =>
      _LayoutSourcesScreenState();
}

class _LayoutSourcesScreenState extends ConsumerState<LayoutSourcesScreen> {
  /// Chosen files: an image file as it is (null), a document's pages.
  final Map<String, Set<int>?> _chosen = {};

  /// Files uploaded here and still being made ready: chosen when they are.
  final Set<String> _awaiting = {};

  /// A document's pages written as "1,2,3-7" (T-517), by file.
  final Map<String, TextEditingController> _ranges = {};

  /// Files whose written pages are not a list of pages.
  final Set<String> _badRanges = {};

  @override
  void dispose() {
    for (final field in _ranges.values) {
      field.dispose();
    }
    super.dispose();
  }

  /// The field for [file], showing [pages]; made when first shown.
  TextEditingController _rangeField(UserFile file, Set<int> pages) =>
      _ranges.putIfAbsent(
        file.id,
        () => TextEditingController(text: formatPageRanges(pages)),
      );

  /// The chips changed: the field says what is chosen now.
  void _showRange(UserFile file) {
    _badRanges.remove(file.id);
    final field = _ranges[file.id];
    final pages = _chosen[file.id];
    if (pages == null) {
      _forgetRange(file.id);
    } else if (field != null) {
      field.text = formatPageRanges(pages);
    }
  }

  /// The file left the layout or changed: its field starts afresh next time.
  /// Disposed after the frame, once the field it served is gone.
  void _forgetRange(String id) {
    _badRanges.remove(id);
    final field = _ranges.remove(id);
    if (field != null) {
      WidgetsBinding.instance.addPostFrameCallback((_) => field.dispose());
    }
  }

  /// "1,2,3-7" typed: those pages are chosen; anything else changes nothing
  /// and says how to write it.
  void _typeRange(UserFile file, String text) => setState(() {
    if (isUnfinishedPageRange(text)) {
      _badRanges.remove(file.id);
      return;
    }
    final pages = parsePageRanges(text, file.pageCount);
    if (pages == null) {
      _badRanges.add(file.id);
      return;
    }
    _badRanges.remove(file.id);
    _chosen[file.id] = pages;
  });

  /// "Yeni fayl yüklə" (T-450): the files tab's ways in, without the scan
  /// and the new layout.
  Future<void> _upload() async {
    final source = await chooseFileSource(context, forLayout: true);
    if (source == null || !mounted) {
      return;
    }
    final files = await addFileFrom(context, ref, source, forLayout: true);
    if (!mounted) {
      return;
    }
    for (final file in files) {
      if (canUseInLayout(file)) {
        _choose(file, true);
      } else {
        setState(() => _awaiting.add(file.id));
      }
    }
  }

  /// An uploaded file that has become ready is chosen; one that failed
  /// stays on the list, saying so.
  void _settle(List<UserFile> files) {
    for (final file in files) {
      if (!_awaiting.contains(file.id)) {
        continue;
      }
      if (canUseInLayout(file)) {
        _awaiting.remove(file.id);
        _choose(file, true);
      }
    }
  }

  /// "Mətni redaktə et" (T-460): a plain text file edited before it goes
  /// into the layout. The edit is converted again and its pages may change,
  /// so it is unchosen and chosen again once it is ready.
  Future<void> _editText(UserFile file) async {
    final saved = await Navigator.of(context, rootNavigator: true).push<bool>(
      MaterialPageRoute(builder: (_) => TextEditorScreen(file: file)),
    );
    if ((saved ?? false) && mounted) {
      setState(() {
        _chosen.remove(file.id);
        _forgetRange(file.id);
        _awaiting.add(file.id);
      });
    }
  }

  /// "Redaktə et" (T-459): an Office document edited before it goes into
  /// the layout - unchosen and chosen again once it is ready, as above.
  Future<void> _editOffice(UserFile file) async {
    final left = await Navigator.of(context, rootNavigator: true).push<bool>(
      MaterialPageRoute(builder: (_) => OfficeEditorScreen(file: file)),
    );
    if ((left ?? false) && mounted) {
      setState(() {
        _chosen.remove(file.id);
        _forgetRange(file.id);
        _awaiting.add(file.id);
      });
    }
  }

  static bool _isImage(UserFile file) =>
      layoutImageExtensions.contains(file.extension);

  void _choose(UserFile file, bool on) => setState(() {
    _forgetRange(file.id);
    if (!on) {
      _chosen.remove(file.id);
    } else if (_isImage(file)) {
      _chosen[file.id] = null;
    } else {
      final first = file.pageCount < layoutDefaultPages
          ? file.pageCount
          : layoutDefaultPages;
      _chosen[file.id] = {for (var page = 1; page <= first; page++) page};
    }
  });

  void _togglePage(UserFile file, int page) => setState(() {
    final pages = {...?_chosen[file.id]};
    if (!pages.remove(page)) {
      pages.add(page);
    }
    // No page left: the file is not in the layout.
    if (pages.isEmpty) {
      _chosen.remove(file.id);
    } else {
      _chosen[file.id] = pages;
    }
    _showRange(file);
  });

  void _toggleAll(UserFile file, bool all) => setState(() {
    if (all) {
      _chosen[file.id] = {
        for (var page = 1; page <= file.pageCount; page++) page,
      };
    } else {
      _chosen.remove(file.id);
    }
    _showRange(file);
  });

  int get _count =>
      _chosen.values.fold(0, (sum, pages) => sum + (pages?.length ?? 1));

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final tokens = context.tokens;
    final theme = Theme.of(context);
    ref.listen(
      filesControllerProvider.select((state) => state.files),
      (_, files) => _settle(files),
    );
    final state = ref.watch(filesControllerProvider);
    final textEditor = ref.watch(featureOnProvider(FeatureKey.txtEditor));
    final flags = ref.watch(featureFlagsProvider);
    final files = state.files.where(canUseInLayout).toList();
    final waiting = [
      for (final file in state.files)
        if (_awaiting.contains(file.id) && !canUseInLayout(file)) file,
    ];
    final busy = state.uploads.isNotEmpty || waiting.isNotEmpty;
    final tooMany = _count > layoutMaxSources;

    final upload = OutlinedButton.icon(
      onPressed: () => unawaited(_upload()),
      icon: const Icon(Icons.upload_file),
      label: Text(l10n.layoutPickUpload),
    );

    return Scaffold(
      appBar: AppBar(title: Text(l10n.layoutPickTitle)),
      body: files.isEmpty && !busy
          ? NeoEmptyState(
              icon: Icons.dashboard_customize_outlined,
              message: l10n.layoutPickEmpty,
              hint: l10n.layoutPickEmptyHint,
              action: upload,
            )
          : ListView(
              padding: const EdgeInsets.all(Spacing.x4),
              children: [
                upload,
                const SizedBox(height: Spacing.x3),
                for (final item in state.uploads) ...[
                  UploadCard(upload: item),
                  const SizedBox(height: Spacing.x2),
                ],
                for (final file in waiting)
                  Card(
                    margin: const EdgeInsets.only(bottom: Spacing.x2),
                    child: ListTile(
                      leading: file.status == FileStatus.failed
                          ? Icon(Icons.error_outline, color: tokens.danger)
                          : const SizedBox.square(
                              dimension: Spacing.x6,
                              child: CircularProgressIndicator(),
                            ),
                      title: Text(file.fileName),
                      subtitle: Text(
                        file.status == FileStatus.failed
                            ? l10n.layoutPickFailed
                            : l10n.layoutPickPreparing,
                        style: file.status == FileStatus.failed
                            ? TextStyle(color: tokens.danger)
                            : null,
                      ),
                    ),
                  ),
                for (final file in files)
                  Card(
                    margin: const EdgeInsets.only(bottom: Spacing.x2),
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.stretch,
                      children: [
                        CheckboxListTile(
                          value: _chosen.containsKey(file.id),
                          title: Text(file.fileName),
                          subtitle: Text(l10n.filesPageCount(file.pageCount)),
                          onChanged: (on) => _choose(file, on ?? false),
                        ),
                        if (textEditor && canEditText(file))
                          Align(
                            alignment: AlignmentDirectional.centerStart,
                            child: Padding(
                              padding: const EdgeInsetsDirectional.only(
                                start: Spacing.x2,
                                bottom: Spacing.x2,
                              ),
                              child: TextButton.icon(
                                key: ValueKey('layoutEditText-${file.id}'),
                                onPressed: () => unawaited(_editText(file)),
                                icon: const Icon(Icons.edit_note_outlined),
                                label: Text(l10n.filesEditText),
                              ),
                            ),
                          ),
                        if (canOpenOfficeEditor(flags, file))
                          Align(
                            alignment: AlignmentDirectional.centerStart,
                            child: Padding(
                              padding: const EdgeInsetsDirectional.only(
                                start: Spacing.x2,
                                bottom: Spacing.x2,
                              ),
                              child: TextButton.icon(
                                key: ValueKey('layoutEditOffice-${file.id}'),
                                onPressed: () => unawaited(_editOffice(file)),
                                icon: const Icon(Icons.edit_document),
                                label: Text(l10n.filesEditOffice),
                              ),
                            ),
                          ),
                        if (_chosen[file.id] case final pages?
                            when file.pageCount > 1)
                          Padding(
                            padding: const EdgeInsets.fromLTRB(
                              Spacing.x4,
                              0,
                              Spacing.x4,
                              Spacing.x3,
                            ),
                            child: Column(
                              crossAxisAlignment: CrossAxisAlignment.start,
                              children: [
                                Text(
                                  l10n.layoutPickPages(pages.length),
                                  style: theme.textTheme.bodyMedium?.copyWith(
                                    color: tokens.neutral600,
                                  ),
                                ),
                                const SizedBox(height: Spacing.x2),
                                Wrap(
                                  spacing: Spacing.x2,
                                  runSpacing: Spacing.x2,
                                  children: [
                                    FilterChip(
                                      label: Text(l10n.layoutPickAllPages),
                                      selected: pages.length == file.pageCount,
                                      onSelected: (all) =>
                                          _toggleAll(file, all),
                                    ),
                                    for (
                                      var page = 1;
                                      page <= file.pageCount;
                                      page++
                                    )
                                      FilterChip(
                                        label: Text('$page'),
                                        selected: pages.contains(page),
                                        onSelected: (_) =>
                                            _togglePage(file, page),
                                      ),
                                  ],
                                ),
                                const SizedBox(height: Spacing.x3),
                                TextField(
                                  key: ValueKey('layoutPages-${file.id}'),
                                  controller: _rangeField(file, pages),
                                  keyboardType: pageRangeKeyboard(),
                                  inputFormatters: [
                                    FilteringTextInputFormatter.allow(
                                      pageRangeCharacters,
                                    ),
                                  ],
                                  autocorrect: false,
                                  enableSuggestions: false,
                                  textInputAction: TextInputAction.done,
                                  decoration: InputDecoration(
                                    labelText: l10n.layoutPickRange,
                                    hintText: l10n.layoutPickRangeHint,
                                    errorText: _badRanges.contains(file.id)
                                        ? l10n.layoutPickRangeInvalid(
                                            file.pageCount,
                                          )
                                        : null,
                                  ),
                                  onChanged: (text) => _typeRange(file, text),
                                ),
                              ],
                            ),
                          ),
                      ],
                    ),
                  ),
              ],
            ),
      bottomNavigationBar: files.isEmpty
          ? null
          : SafeArea(
              child: Padding(
                padding: const EdgeInsets.all(Spacing.x4),
                child: Column(
                  mainAxisSize: MainAxisSize.min,
                  crossAxisAlignment: CrossAxisAlignment.stretch,
                  children: [
                    if (tooMany) ...[
                      Text(
                        l10n.layoutPickTooMany(layoutMaxSources, _count),
                        textAlign: TextAlign.center,
                        style: theme.textTheme.bodyMedium?.copyWith(
                          color: tokens.danger,
                        ),
                      ),
                      const SizedBox(height: Spacing.x2),
                    ],
                    NeoPrimaryButton(
                      label: l10n.layoutPickContinue,
                      onPressed: _chosen.isEmpty || tooMany
                          ? null
                          : () => Navigator.pop(context, [
                              for (final file in files)
                                if (_chosen.containsKey(file.id))
                                  if (_chosen[file.id] case final pages?)
                                    for (final page in pages.toList()..sort())
                                      LayoutSource(file, page)
                                  else
                                    LayoutSource(file),
                            ]),
                    ),
                  ],
                ),
              ),
            ),
    );
  }
}

/// The keyboard for a pages field (T-518): the digits with "," and "-" on it.
/// Android's number pad with sign and decimal has both (Gboard: "–", ",",
/// ".", space - checked on the emulator); the date pad there has no comma.
/// iOS's decimal pad has no dash, its numbers-and-punctuation one has both.
TextInputType pageRangeKeyboard() => defaultTargetPlatform == TargetPlatform.iOS
    ? TextInputType.datetime
    : const TextInputType.numberWithOptions(signed: true, decimal: true);
