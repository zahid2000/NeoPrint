import { describe, expect, it } from 'vitest';

import { boxes, codecOf, find, joinMinutes, splitHeader } from './mp4';
import { box, fragment, header, minute, u32 } from './mp4.testing';

/** Each fragment's sequence number and start time in a file. */
function fragmentsOf(file: Uint8Array): [number, number][] {
  const view = new DataView(file.buffer, file.byteOffset, file.byteLength);
  return boxes(file)
    .filter((item) => item.type === 'moof')
    .map((moof) => {
      const mfhd = find(file, ['mfhd'], moof.body, moof.end)!;
      const tfdt = find(file, ['traf', 'tfdt'], moof.body, moof.end)!;
      return [view.getUint32(mfhd.body + 4), view.getUint32(tfdt.body + 4)];
    });
}

describe('mp4 (T-507, T-508)', () => {
  it('reads the codec the kiosk encoded with, for MediaSource', () => {
    expect(codecOf(header())).toBe('avc1.42C01F');
    expect(codecOf(header(0x28))).toBe('avc1.42C028');
    expect(codecOf(box('ftyp', u32(0)))).toBeNull();
  });

  it('splits the header from the fragments', () => {
    const file = minute(fragment(1, 0, 10));
    const split = splitHeader(file)!;
    expect(split.header).toEqual(header());
    expect(boxes(split.rest).map((item) => item.type)).toEqual(['moof', 'mdat']);
    expect(splitHeader(fragment(1, 0, 1))).toBeNull();
  });

  it('joins minutes into one file whose times run on from one minute to the next', () => {
    // Two fragments of ten samples (1024 each) a minute, every minute starting at zero.
    const first = minute(fragment(1, 0, 10), fragment(2, 10240, 10));
    const second = minute(fragment(1, 0, 10), fragment(2, 10240, 10));
    const third = minute(fragment(1, 0, 5));

    const { data, joined } = joinMinutes([first, second, third]);

    expect(joined).toBe(3);
    expect(boxes(data).filter((item) => item.type === 'moov')).toHaveLength(1);
    expect(fragmentsOf(data)).toEqual([
      [1, 0],
      [2, 10240],
      [3, 20480],
      [4, 30720],
      [5, 40960],
    ]);
    // The minutes fetched for the player are not changed.
    expect(fragmentsOf(second)).toEqual([
      [1, 0],
      [2, 10240],
    ]);
  });

  it('stops before a minute recorded another way: one header cannot play it', () => {
    const other = new Uint8Array([...header(0x28), ...fragment(1, 0, 10)]);

    const { data, joined } = joinMinutes([
      minute(fragment(1, 0, 10)),
      other,
      minute(fragment(1, 0, 10)),
    ]);

    expect(joined).toBe(1);
    expect(fragmentsOf(data)).toEqual([[1, 0]]);
  });
});
