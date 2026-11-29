/// Pages written the way a printer's dialog takes them (T-517): "1,2,3-7".
library;

/// The pages [text] names, or null when it is not a list of pages and ranges
/// within 1..[pageCount]. Spaces are ignored; a range may use an en dash.
Set<int>? parsePageRanges(String text, int pageCount) {
  final cleaned = text.replaceAll(RegExp(r'\s'), '').replaceAll('–', '-');
  if (cleaned.isEmpty) {
    return null;
  }
  final pages = <int>{};
  for (final part in cleaned.split(',')) {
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
