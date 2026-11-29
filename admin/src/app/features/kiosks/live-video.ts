import { codecOf, splitHeader } from './mp4';

/** Further behind the newest picture than this, the player jumps to it (T-507). */
export const LIVE_MAX_LAG_S = 2.5;

/** Where it lands after a jump: just before the newest picture, so it does not wait at once. */
export const LIVE_JUMP_TO_S = 0.4;

/** Played video older than this is dropped from the browser's memory. */
export const LIVE_KEEP_S = 20;

/**
 * The kiosk's live video in a `<video>` (T-507): MediaSource fed with the
 * fragments the backend relays, in "sequence" mode so a skipped fragment or
 * a gap is not a stall. A new stream (FFmpeg started again) starts over.
 */
export class LiveVideoPlayer {
  private source: MediaSource | null = null;
  private buffer: SourceBuffer | null = null;
  private url: string | null = null;
  private readonly queue: Uint8Array[] = [];

  constructor(private readonly video: HTMLVideoElement) {}

  /** Whether this browser can play the live video at all. */
  static supported(): boolean {
    return typeof MediaSource !== 'undefined';
  }

  /**
   * A new stream: its header, and the fragment that came with it. False when
   * the browser cannot play what the kiosk encodes.
   */
  async start(data: Uint8Array): Promise<boolean> {
    this.stop();
    const split = splitHeader(data);
    const codec = split ? codecOf(split.header) : null;
    const type = `video/mp4; codecs="${codec}"`;
    if (!codec || !MediaSource.isTypeSupported(type)) {
      return false;
    }

    const source = new MediaSource();
    this.source = source;
    this.url = URL.createObjectURL(source);
    this.video.src = this.url;
    await new Promise<void>((resolve) =>
      source.addEventListener('sourceopen', () => resolve(), { once: true }),
    );
    if (this.source !== source) {
      return false;
    }

    const buffer = source.addSourceBuffer(type);
    buffer.mode = 'sequence';
    buffer.addEventListener('updateend', () => this.afterAppend());
    this.buffer = buffer;
    this.append(data);
    return true;
  }

  /** Fragments of the stream started. */
  append(data: Uint8Array): void {
    if (!this.buffer || data.length === 0) {
      return;
    }
    this.queue.push(data);
    this.pump();
  }

  stop(): void {
    this.queue.length = 0;
    this.buffer = null;
    if (this.source?.readyState === 'open') {
      try {
        this.source.endOfStream();
      } catch {
        // Already ending.
      }
    }
    this.source = null;
    if (this.url) {
      URL.revokeObjectURL(this.url);
      this.url = null;
    }
    this.video.removeAttribute('src');
  }

  private pump(): void {
    const buffer = this.buffer;
    if (!buffer || buffer.updating || this.queue.length === 0) {
      return;
    }
    try {
      buffer.appendBuffer(this.queue.shift() as BufferSource);
    } catch {
      // Full, or the stream broke: what is queued goes; the next fragment tries again.
      this.queue.length = 0;
    }
  }

  /** After each fragment: keep up with the kiosk, forget what was played, append the next. */
  private afterAppend(): void {
    const buffer = this.buffer;
    const ranges = this.video.buffered;
    if (buffer && ranges.length > 0) {
      const end = ranges.end(ranges.length - 1);
      if (end - this.video.currentTime > LIVE_MAX_LAG_S) {
        this.video.currentTime = Math.max(0, end - LIVE_JUMP_TO_S);
      }
      const start = ranges.start(0);
      if (this.video.currentTime - start > LIVE_KEEP_S * 2 && !buffer.updating) {
        buffer.remove(start, this.video.currentTime - LIVE_KEEP_S);
        return;
      }
    }
    if (this.video.paused) {
      void this.video.play().catch(() => undefined);
    }
    this.pump();
  }
}
