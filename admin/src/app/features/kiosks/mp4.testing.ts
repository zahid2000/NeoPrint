/** Small fragmented MP4 files for the camera specs (T-507, T-508). */

/** An ISO BMFF box: size, type, content. */
export function box(type: string, ...parts: Uint8Array[]): Uint8Array<ArrayBuffer> {
  const size = 8 + parts.reduce((total, part) => total + part.length, 0);
  const out = new Uint8Array(size);
  new DataView(out.buffer).setUint32(0, size);
  out.set(
    [...type].map((ch) => ch.charCodeAt(0)),
    4,
  );
  let at = 8;
  for (const part of parts) {
    out.set(part, at);
    at += part.length;
  }
  return out;
}

export const u32 = (...values: number[]): Uint8Array<ArrayBuffer> => {
  const out = new Uint8Array(values.length * 4);
  values.forEach((value, index) => new DataView(out.buffer).setUint32(index * 4, value));
  return out;
};

/** A one-track header as FFmpeg writes it: timescale 10240, one sample a tenth of a second by default. */
export function header(level = 0x1f): Uint8Array<ArrayBuffer> {
  const avcC = box('avcC', new Uint8Array([1, 0x42, 0xc0, level, 0xff]));
  const avc1 = box('avc1', new Uint8Array(78), avcC);
  const stsd = box('stsd', u32(0, 1), avc1);
  const mdhd = box('mdhd', u32(0, 0, 0, 10240, 0));
  const trak = box('trak', box('mdia', mdhd, box('minf', box('stbl', stsd))));
  const trex = box('trex', u32(0, 1, 1, 1024, 0, 0));
  return new Uint8Array([...box('ftyp', u32(0)), ...box('moov', trak, box('mvex', trex))]);
}

/** A fragment starting at `time`, of `samples` samples of the default length. */
export function fragment(sequence: number, time: number, samples: number): Uint8Array<ArrayBuffer> {
  const tfhd = box('tfhd', u32(0x020000, 1));
  const tfdt = box('tfdt', u32(0, time));
  const trun = box('trun', u32(0, samples));
  return new Uint8Array([
    ...box('moof', box('mfhd', u32(0, sequence)), box('traf', tfhd, tfdt, trun)),
    ...box('mdat', new Uint8Array([9, 9])),
  ]);
}

export const minute = (...fragments: Uint8Array[]): Uint8Array<ArrayBuffer> =>
  new Uint8Array([...header(), ...fragments.flatMap((part) => [...part])]);
