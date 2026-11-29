import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideTranslateService, TranslateService } from '@ngx-translate/core';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { CameraFootage } from '../../core/api/camera-api.service';
import { translations } from '../../core/i18n/translations';
import { KioskCameraComponent } from './kiosk-camera.component';
import { LiveVideoPlayer } from './live-video';
import { fragment, minute as mp4Minute } from './mp4.testing';

const base = '/api/admin/kiosks/k-1/camera';
const tick = (ms = 0): Promise<void> => new Promise((resolve) => setTimeout(resolve, ms));

function footage(partial: Partial<CameraFootage> = {}): CameraFootage {
  return { cameraOn: true, minutes: [], request: null, ...partial };
}

function minute(id: string, start: string) {
  return { id, start, end: start, bytes: 1000, fetched: false, expiresAt: start };
}

/** Kiosk detail → "Kamera" (T-483). */
describe('KioskCameraComponent', () => {
  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideTranslateService({ fallbackLang: 'az', lang: 'az' }),
      ],
    });
    const translate = TestBed.inject(TranslateService);
    translate.setTranslation('az', translations.az);
    translate.use('az');

    let next = 0;
    URL.createObjectURL = vi.fn(() => `blob:test-${next++}`);
    URL.revokeObjectURL = vi.fn();
  });

  afterEach(() => TestBed.inject(HttpTestingController).verify());

  async function create(first: CameraFootage) {
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(KioskCameraComponent);
    fixture.componentRef.setInput('kioskId', 'k-1');
    fixture.componentRef.setInput('kioskCode', 'K-1042');
    fixture.detectChanges();

    http.expectOne((r) => r.url === `${base}/footage`).flush(first);
    await fixture.whenStable();
    await tick();
    fixture.detectChanges();

    return { http, fixture, host: fixture.nativeElement as HTMLElement };
  }

  it('says the camera is off when it is, and offers nothing to watch', async () => {
    const { host } = await create(footage({ cameraOn: false }));

    expect(host.textContent).toContain('Bu kioskda kamera söndürülüb');
    expect(host.querySelector('[data-watch]')).toBeNull();
  });

  it('watches live: asks the kiosk, shows each frame, and stops - on the button and on leaving (T-483)', async () => {
    const { http, fixture, host } = await create(footage());

    host.querySelector<HTMLButtonElement>('[data-watch]')!.click();
    const start = http.expectOne(`${base}/live`);
    expect(start.request.method).toBe('POST');
    start.flush({ live: true });
    await tick(20);
    fixture.detectChanges();

    http.expectOne(`${base}/live/frame`).flush(new Blob([new Uint8Array([0xff, 0xd8])]), {
      headers: { 'X-Frame-At': '2026-11-28T16:42:05Z' },
    });
    await tick();
    fixture.detectChanges();

    expect(host.querySelector('[data-live] img')?.getAttribute('src')).toBe('blob:test-0');
    expect(host.textContent).toContain('Canlı');
    expect(host.querySelector('[data-silent]')).toBeNull();

    host.querySelector<HTMLButtonElement>('[data-stop]')!.click();
    expect(http.expectOne(`${base}/live`).request.method).toBe('DELETE');
    fixture.detectChanges();
    expect(host.querySelector('[data-live] img')).toBeNull();

    // Watching again, then leaving the tab: the watch ends too.
    fixture.componentInstance.startLive();
    http.expectOne(`${base}/live`).flush({ live: true });
    await tick(20);
    http.expectOne(`${base}/live/frame`).flush(null, { status: 204, statusText: 'No Content' });
    fixture.destroy();
    expect(http.expectOne(`${base}/live`).request.method).toBe('DELETE');
  });

  it('opened from an order: shows the quarter hour from five minutes before it at once (T-484)', async () => {
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(KioskCameraComponent);
    fixture.componentRef.setInput('kioskId', 'k-1');
    fixture.componentRef.setInput('at', '2026-11-28T16:45:00Z');
    fixture.detectChanges();

    const first = http.expectOne((r) => r.url === `${base}/footage`);
    expect(first.request.params.get('from')).toBe('2026-11-28T16:40:00.000Z');
    expect(first.request.params.get('to')).toBe('2026-11-28T16:55:00.000Z');
    first.flush(footage());
    await tick();

    // Without "Göstər": the same span is shown.
    const shown = http.expectOne((r) => r.url === `${base}/footage`);
    expect(shown.request.params.get('from')).toBe('2026-11-28T16:40:00.000Z');
    shown.flush(footage({ minutes: [minute('m1', '2026-11-28T16:44:00Z')] }));
    await tick();
    http.expectOne(`${base}/footage/m1`).flush(new Blob([new Uint8Array([1])]));
    await tick();
    fixture.detectChanges();

    const host = fixture.nativeElement as HTMLElement;
    expect(host.querySelectorAll('[data-minute]').length).toBe(1);
    fixture.destroy();
  });

  it('watches the live video: the header and newest fragment first, then what is newer (T-507)', async () => {
    // A browser with MediaSource; the player itself is tried in Chrome (docs/KIOSK_CAMERA.md).
    (globalThis as { MediaSource?: unknown }).MediaSource = class {};
    const player = { start: vi.fn(async () => true), append: vi.fn(), stop: vi.fn() };
    try {
      const { http, fixture, host } = await create(footage());
      vi.spyOn(
        fixture.componentInstance as unknown as { createPlayer(video: HTMLVideoElement): unknown },
        'createPlayer',
      ).mockReturnValue(player as unknown as LiveVideoPlayer);

      host.querySelector<HTMLButtonElement>('[data-watch]')!.click();
      http.expectOne(`${base}/live`).flush({ live: true });
      await tick(20);

      const first = http.expectOne((r) => r.url === `${base}/live/video`);
      expect(first.request.params.keys()).toEqual([]);
      first.flush(new Uint8Array([1, 2, 3]).buffer, {
        headers: {
          'X-Live-Header': '1',
          'X-Live-Stream': 's-1',
          'X-Live-Sequence': '7',
          'X-Frame-At': '2026-11-28T16:42:05Z',
        },
      });
      await tick();
      fixture.detectChanges();

      expect(player.start).toHaveBeenCalledWith(new Uint8Array([1, 2, 3]));
      expect(host.querySelector<HTMLVideoElement>('[data-live-video]')!.hidden).toBe(false);
      expect(host.textContent).toContain('Canlı');

      await tick(300);
      const next = http.expectOne((r) => r.url === `${base}/live/video`);
      expect(next.request.params.get('stream')).toBe('s-1');
      expect(next.request.params.get('after')).toBe('7');
      next.flush(new Uint8Array([4]).buffer, {
        headers: { 'X-Live-Header': '0', 'X-Live-Stream': 's-1', 'X-Live-Sequence': '8' },
      });
      await tick();
      expect(player.append).toHaveBeenCalledWith(new Uint8Array([4]));

      host.querySelector<HTMLButtonElement>('[data-stop]')!.click();
      expect(http.expectOne(`${base}/live`).request.method).toBe('DELETE');
      expect(player.stop).toHaveBeenCalled();
      // A poll already on its way may still be answered.
      http
        .match((r) => r.url === `${base}/live/video`)
        .forEach((r) => r.flush(null, { status: 204, statusText: 'No Content' }));
    } finally {
      delete (globalThis as { MediaSource?: unknown }).MediaSource;
    }
  });

  it('downloads the whole span as one file and forgets it when the span changes (T-508, T-509)', async () => {
    const { http, fixture, host } = await create(footage());
    const clicked: string[] = [];
    const anchorClick = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (
      this: HTMLAnchorElement,
    ) {
      clicked.push(this.download);
    });

    host.querySelector<HTMLButtonElement>('[data-show]')!.click();
    http
      .expectOne((r) => r.url === `${base}/footage`)
      .flush(
        footage({
          minutes: [minute('m1', '2026-11-28T16:40:00Z'), minute('m2', '2026-11-28T16:41:00Z')],
        }),
      );
    await tick();
    http.expectOne(`${base}/footage/m1`).flush(new Blob([new Uint8Array([1])]));
    await tick();
    fixture.detectChanges();

    host.querySelector<HTMLButtonElement>('[data-download-span]')!.click();
    for (const id of ['m1', 'm2']) {
      // Each minute is read out of its blob before the next is asked for.
      let asked = http.match(`${base}/footage/${id}`);
      for (let i = 0; i < 20 && asked.length === 0; i++) {
        await tick(5);
        asked = http.match(`${base}/footage/${id}`);
      }
      expect(asked).toHaveLength(1);
      asked[0].flush(mp4Minute(fragment(1, 0, 10)).buffer);
    }
    await tick(20);
    fixture.detectChanges();

    expect(clicked).toHaveLength(1);
    expect(clicked[0]).toMatch(/^K-1042-\d{8}-\d{4}-\d{4}\.mp4$/);
    expect(host.querySelector('[data-span-partial]')).toBeNull();

    // Another start time: the old span's answer is not shown for it (T-509).
    fixture.componentInstance.setTime('17:10');
    fixture.detectChanges();
    expect(host.querySelector('[data-minute]')).toBeNull();
    expect(host.querySelector('[data-download-span]')).toBeNull();
    anchorClick.mockRestore();
    fixture.destroy();
  });

  it('plays the minutes on the server and offers to fetch the rest from the kiosk (T-483)', async () => {
    const { http, fixture, host } = await create(footage());

    host.querySelector<HTMLButtonElement>('[data-show]')!.click();
    http
      .expectOne((r) => r.url === `${base}/footage`)
      .flush(
        footage({
          minutes: [minute('m1', '2026-11-28T16:40:00Z'), minute('m2', '2026-11-28T16:41:00Z')],
        }),
      );
    await tick();
    http.expectOne(`${base}/footage/m1`).flush(new Blob([new Uint8Array([1, 2])]));
    await tick();
    fixture.detectChanges();

    expect(host.querySelector('video.camera__player')?.getAttribute('src')).toBe('blob:test-0');
    expect(host.querySelectorAll('[data-minute]').length).toBe(2);
    expect(host.querySelector('[data-missing]')?.textContent).toContain('2 dəqiqəsi serverdədir');
    expect(host.querySelector('a[download]')?.getAttribute('download')).toMatch(
      /^K-1042-\d{8}-\d{4}\.mp4$/,
    );

    // The minute ends: the next plays.
    const playing = fixture.componentInstance.next();
    http.expectOne(`${base}/footage/m2`).flush(new Blob([new Uint8Array([3])]));
    await playing;

    host.querySelector<HTMLButtonElement>('[data-fetch-button]')!.click();
    const asked = http.expectOne(`${base}/footage/requests`);
    expect(asked.request.method).toBe('POST');
    asked.flush({
      id: 'r1',
      from: '2026-11-28T16:40:00Z',
      to: '2026-11-28T16:55:00Z',
      status: 'Pending',
      delivered: 0,
      createdAt: new Date().toISOString(),
      deliveredAt: null,
    });
    await tick();
    fixture.detectChanges();

    expect(host.querySelector('[data-fetch="sending"]')?.textContent).toContain(
      'Kiosk dəqiqələri göndərir',
    );
    expect(host.querySelector('[data-missing]')).toBeNull();
    fixture.destroy();
  });

  it('says so when the kiosk had nothing of the span', async () => {
    const { http, fixture, host } = await create(footage());

    host.querySelector<HTMLButtonElement>('[data-show]')!.click();
    http
      .expectOne((r) => r.url === `${base}/footage`)
      .flush(
        footage({
          request: {
            id: 'r1',
            from: '2026-11-28T16:40:00Z',
            to: '2026-11-28T16:55:00Z',
            status: 'Delivered',
            delivered: 0,
            createdAt: '2026-11-28T16:56:00Z',
            deliveredAt: '2026-11-28T16:56:10Z',
          },
        }),
      );
    await tick();
    fixture.detectChanges();

    expect(host.querySelector('[data-fetch="nothing"]')?.textContent).toContain(
      'Kiosk bu aralıqda yazı tapmadı',
    );
    expect(host.querySelector('[data-fetch-button]')).toBeNull();
  });
});
