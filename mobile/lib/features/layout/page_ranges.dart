/// Pages written the way a printer's dialog takes them (T-517): "1,2,3-7".
library;

/// What may be typed into a pages field (T-518): digits, the separators and
/// every dash a phone keyboard may give.
final pageRangeCharacters = RegExp(r'[0-9,;.\s\-–—−‒]');

/// Any dash a keyboard gives for a range: "-", "–", "—", "−", "‒".
final _dash = RegExp(r'\s*[\-–—−‒]\s*');

/// Between pages and ranges: a comma, or what a keyboard without one gives
/// instead - a semicolon, a full stop or a space (T-518).
final _separator = RegExp(r'[,;.\s]+');

/// The pages [text] names, or null when it is not a list of pages and ranges
/// within 1..[pageCount]. "1,2,3-7", "1 3 5-7", "1.3–5" and "1, 2, 3 - 7"
/// all read alike; a separator left at the end (while typing) is ignored.
Set<int>? parsePageRanges(String text, int pageCount) {
  final parts = text
      .replaceAll(_dash, '-')
      .split(_separator)
      .where((part) => part.isNotEmpty)
      .toList();
  if (parts.isEmpty) {
    return null;
  }
  final pages = <int>{};
  for (final part in parts) {
    final match = RegExp(r'^(\d+)(?:-(\d+))?$').firstMatch(part);
    if (match == null) {
      return null;
    }
    final first = int.parse(match.group(1)!);
    final last = match.group(2) == null ? first : int.parse(match.group(2)!);
    if (first < 1 || last < first || last > pageCount) {
      return null;
    }
    for (var page = first; page <= last; page++) {
      pages.add(page);
    }
  }
  return pages;
}

/// True while a range is half written ("3-"): no error for it yet, and the
/// choice stays as it was until the last page is typed.
bool isUnfinishedPageRange(String text) =>
    RegExp(r'[\-–—−‒]\s*$').hasMatch(text);

/// [pages] written short, in order: {1, 2, 3, 5} is "1-3,5".
String formatPageRanges(Iterable<int> pages) {
  final sorted = pages.toSet().toList()..sort();
  final parts = <String>[];
  var index = 0;
  while (index < sorted.length) {
    final first = sorted[index];
    var last = first;
    while (index + 1 < sorted.length && sorted[index + 1] == last + 1) {
      index++;
      last = sorted[index];
    }
    parts.add(first == last ? '$first' : '$first-$last');
    index++;
  }
  return parts.join(',');
}
