/**
 * Just enough of fragmented MP4 (ISO BMFF) for the kiosk camera (T-507,
 * T-508): the kiosk records fragmented MP4 - a header (`ftyp` + `moov`), then
 * `moof` + `mdat` pairs - and sends its live view the same way.
 *
 * Nothing here decodes video: boxes are found, a few numbers in them read
 * and, to join minutes into one file, the fragments' times rewritten.
 */

export interface Box {
  readonly type: string;
  /** Where the box starts, its header included. */
  readonly start: number;
  /** Where its content starts. */
  readonly body: number;
  /** Where it ends. */
  readonly end: number;
}

/** The boxes one after another in `[from, to)`; stops at one that does not fit. */
export function boxes(data: Uint8Array, from = 0, to = data.length): Box[] {
  const view = new DataView(data.buffer, data.byteOffset, data.byteLength);
  const found: Box[] = [];
  let at = from;
  while (at + 8 <= to) {
    let size = view.getUint32(at);
    const type = String.fromCharCode(data[at + 4], data[at + 5], data[at + 6], data[at + 7]);
    let header = 8;
    if (size === 1) {
      if (at + 16 > to) {
        break;
      }
      size = Number(view.getBigUint64(at + 8));
      header = 16;
    } else if (size === 0) {
      size = to - at;
    }
    if (size < header || at + size > to) {
      break;
    }
    found.push({ type, start: at, body: at + header, end: at + size });
    at += size;
  }
  return found;
}

/** The first box of a type along a path, as `['moov', 'trak', 'mdia', 'mdhd']`. */
export function find(
  data: Uint8Array,
  path: readonly string[],
  from = 0,
  to = data.length,
): Box | null {
  let range: [number, number] = [from, to];
  let box: Box | null = null;
  for (const type of path) {
    box = boxes(data, range[0], range[1]).find((candidate) => candidate.type === type) ?? null;
    if (!box) {
      return null;
    }
    range = [box.body, box.end];
  }
  return box;
}

/** The header (`ftyp` + `moov`) and what follows it, or null when there is no `moov`. */
export function splitHeader(data: Uint8Array): { header: Uint8Array; rest: Uint8Array } | null {
  const top = boxes(data);
  const moov = top.find((box) => box.type === 'moov');
  if (!moov) {
    return null;
  }
  return { header: data.subarray(0, moov.end), rest: data.subarray(moov.end) };
}

/**
 * The codec for MediaSource, from the header's `avcC`: `avc1.42C01F` -
 * profile, its constraints and the level, as the encoder wrote them.
 */
export function codecOf(header: Uint8Array): string | null {
  const stsd = find(header, ['moov', 'trak', 'mdia', 'minf', 'stbl', 'stsd']);
  if (!stsd) {
    return null;
  }
  // stsd: version and flags (4), entry count (4), then the sample entries.
  const entry = boxes(header, stsd.body + 8, stsd.end)[0];
  if (!entry || (entry.type !== 'avc1' && entry.type !== 'avc3')) {
    return null;
  }
  // A visual sample entry's own fields take 78 bytes before its boxes.
  const avcC = boxes(header, entry.body + 78, entry.end).find((box) => box.type === 'avcC');
  if (!avcC || avcC.body + 4 > avcC.end) {
    return null;
  }
  const hex = (value: number): string => value.toString(16).toUpperCase().padStart(2, '0');
  const [, profile, constraints, level] = header.subarray(avcC.body, avcC.body + 4);
  return `${entry.type}.${hex(profile)}${hex(constraints)}${hex(level)}`;
}

interface Track {
  readonly timescale: number;
  readonly defaultDuration: number;
  /** The sample description: two files join only when it is the same. */
  readonly stsd: Uint8Array;
}

function trackOf(header: Uint8Array): Track | null {
  const moov = find(header, ['moov']);
  if (
    !moov ||
    boxes(header, moov.body, moov.end).filter((box) => box.type === 'trak').length !== 1
  ) {
    return null;
  }
  const view = new DataView(header.buffer, header.byteOffset, header.byteLength);
  const mdhd = find(header, ['moov', 'trak', 'mdia', 'mdhd']);
  const stsd = find(header, ['moov', 'trak', 'mdia', 'minf', 'stbl', 'stsd']);
  if (!mdhd || !stsd) {
    return null;
  }
  const timescale = view.getUint32(mdhd.body + (header[mdhd.body] === 1 ? 20 : 12));
  const trex = find(header, ['moov', 'mvex', 'trex']);
  // trex: version and flags, track, description index, then the default duration.
  const defaultDuration = trex ? view.getUint32(trex.body + 12) : 0;
  return { timescale, defaultDuration, stsd: header.subarray(stsd.start, stsd.end) };
}

const same = (a: Uint8Array, b: Uint8Array): boolean =>
  a.length === b.length && a.every((value, index) => value === b[index]);

/**
 * Moves one file's fragments `offset` later and numbers them on from
 * `sequence`, in place. Answers where its last sample ends, on the same clock.
 */
function shiftFragments(
  rest: Uint8Array,
  track: Track,
  offset: bigint,
  sequence: { next: number },
): bigint {
  const view = new DataView(rest.buffer, rest.byteOffset, rest.byteLength);
  // A minute with no picture in it takes no time.
  let end = offset;
  for (const moof of boxes(rest).filter((box) => box.type === 'moof')) {
    const mfhd = find(rest, ['mfhd'], moof.body, moof.end);
    if (mfhd) {
      view.setUint32(mfhd.body + 4, sequence.next++);
    }
    for (const traf of boxes(rest, moof.body, moof.end).filter((box) => box.type === 'traf')) {
      const inner = boxes(rest, traf.body, traf.end);
      const tfhd = inner.find((box) => box.type === 'tfhd');
      const tfdt = inner.find((box) => box.type === 'tfdt');
      if (!tfhd || !tfdt) {
        throw new Error('A fragment without its times cannot be moved.');
      }
      const tfhdFlags = view.getUint32(tfhd.body) & 0xffffff;
      let fieldAt = tfhd.body + 8 + (tfhdFlags & 0x01 ? 8 : 0) + (tfhdFlags & 0x02 ? 4 : 0);
      const defaultDuration = tfhdFlags & 0x08 ? view.getUint32(fieldAt) : track.defaultDuration;
      fieldAt += tfhdFlags & 0x08 ? 4 : 0;

      const wide = rest[tfdt.body] === 1;
      const base = wide ? view.getBigUint64(tfdt.body + 4) : BigInt(view.getUint32(tfdt.body + 4));
      const moved = base + offset;
      if (wide) {
        view.setBigUint64(tfdt.body + 4, moved);
      } else if (moved > 0xffffffffn) {
        throw new Error('The joined file is too long for this fragment.');
      } else {
        view.setUint32(tfdt.body + 4, Number(moved));
      }

      let time = moved;
      for (const trun of inner.filter((box) => box.type === 'trun')) {
        const flags = view.getUint32(trun.body) & 0xffffff;
        const count = view.getUint32(trun.body + 4);
        let at = trun.body + 8 + (flags & 0x01 ? 4 : 0) + (flags & 0x04 ? 4 : 0);
        const each =
          (flags & 0x100 ? 4 : 0) +
          (flags & 0x200 ? 4 : 0) +
          (flags & 0x400 ? 4 : 0) +
          (flags & 0x800 ? 4 : 0);
        for (let sample = 0; sample < count; sample++) {
          time += BigInt(flags & 0x100 ? view.getUint32(at) : defaultDuration);
          at += each;
        }
      }
      end = time > end ? time : end;
    }
  }
  return end;
}

/** What {@link joinMinutes} made: the file, and how many minutes are in it. */
export interface Joined {
  readonly data: Uint8Array<ArrayBuffer>;
  readonly joined: number;
}

/**
 * The span's minutes as one file (T-508): the first minute's header, then
 * every minute's fragments, each moved to where the one before it ended.
 * Minutes recorded another way (another size or encoder, after a setting
 * changed) cannot share the header: the file stops before the first of them.
 */
export function joinMinutes(files: readonly Uint8Array[]): Joined {
  const parts: Uint8Array[] = [];
  let first: Track | null = null;
  let offset = 0n;
  const sequence = { next: 1 };
  let joined = 0;

  for (const file of files) {
    const split = splitHeader(file);
    const track = split ? trackOf(split.header) : null;
    if (!split || !track) {
      break;
    }
    if (first === null) {
      first = track;
      parts.push(split.header);
    } else if (track.timescale !== first.timescale || !same(track.stsd, first.stsd)) {
      break;
    }
    // A copy: the minute fetched for the player stays as it came.
    const rest = split.rest.slice();
    try {
      offset = shiftFragments(rest, track, offset, sequence);
    } catch {
      break;
    }
    parts.push(rest);
    joined++;
  }

  const data = new Uint8Array(parts.reduce((total, part) => total + part.length, 0));
  let at = 0;
  for (const part of parts) {
    data.set(part, at);
    at += part.length;
  }
  return { data, joined };
}
