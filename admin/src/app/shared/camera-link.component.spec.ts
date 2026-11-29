import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { provideTranslateService, TranslateService } from '@ngx-translate/core';
import { describe, expect, it } from 'vitest';

import { AuthService } from '../core/auth/auth.service';
import { translations } from '../core/i18n/translations';
import { CameraLinkComponent } from './camera-link.component';

/** "Kamera görüntüsü" on an order and a refund investigation (T-484). */
describe('CameraLinkComponent', () => {
  function create(permissions: string[], at: string | null = '2026-11-29T10:20:00Z') {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideTranslateService({ fallbackLang: 'az', lang: 'az' }),
        { provide: AuthService, useValue: { can: (p: string) => permissions.includes(p) } },
      ],
    });
    const translate = TestBed.inject(TranslateService);
    translate.setTranslation('az', translations.az);
    translate.use('az');

    const fixture = TestBed.createComponent(CameraLinkComponent);
    fixture.componentRef.setInput('kioskId', 'k-7');
    fixture.componentRef.setInput('at', at);
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  }

  it('opens the kiosk camera tab at that moment for whoever may watch it', () => {
    const host = create(['camera.view', 'kiosks.view']);

    const link = host.querySelector<HTMLAnchorElement>('[data-camera-link]')!;
    expect(link.textContent).toContain('Kamera görüntüsü');
    const href = new URL(link.href);
    expect(href.pathname).toBe('/kiosks/k-7');
    expect(href.searchParams.get('tab')).toBe('camera');
    expect(href.searchParams.get('at')).toBe('2026-11-29T10:20:00Z');
    expect(host.textContent).toContain('audit');
  });

  it('is not there without the camera permission, the kiosk permission or a moment', () => {
    expect(create(['kiosks.view']).querySelector('[data-camera-link]')).toBeNull();
    TestBed.resetTestingModule();
    expect(create(['camera.view']).querySelector('[data-camera-link]')).toBeNull();
    TestBed.resetTestingModule();
    expect(
      create(['camera.view', 'kiosks.view'], null).querySelector('[data-camera-link]'),
    ).toBeNull();
  });
});
