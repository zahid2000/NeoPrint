import { Component, computed, inject, input } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { RouterLink } from '@angular/router';
import { TranslatePipe } from '@ngx-translate/core';

import { AuthService } from '../core/auth/auth.service';
import { Permissions } from '../core/auth/auth.models';

/**
 * "Kamera görüntüsü" beside an order or a refund investigation (T-484,
 * docs/DESIGN_SYSTEM.md): the kiosk's "Kamera" tab opened at that moment.
 * Shown only to whoever may watch the camera and open the kiosk; every look
 * is audited there.
 */
@Component({
  selector: 'app-camera-link',
  imports: [MatButtonModule, MatIconModule, RouterLink, TranslatePipe],
  template: `
    @if (visible()) {
      <div class="camera-link">
        <a
          mat-stroked-button
          [routerLink]="['/kiosks', kioskId()]"
          [queryParams]="{ tab: 'camera', at: at() }"
          data-camera-link
        >
          <mat-icon>videocam</mat-icon>
          {{ 'camera.footageLink' | translate }}
        </a>
        <span class="neo-caption">{{ 'camera.footageLinkHint' | translate }}</span>
      </div>
    }
  `,
  styles: `
    .camera-link {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      gap: var(--space-2) var(--space-3);
    }
  `,
})
export class CameraLinkComponent {
  private readonly auth = inject(AuthService);

  readonly kioskId = input<string | null | undefined>(null);
  /** The moment to look at (ISO): the camera shows from five minutes before. */
  readonly at = input<string | null | undefined>(null);

  readonly visible = computed(
    () =>
      !!this.kioskId() &&
      !!this.at() &&
      this.auth.can(Permissions.cameraView) &&
      this.auth.can(Permissions.kiosksView),
  );
}
