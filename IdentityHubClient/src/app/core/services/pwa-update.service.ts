import {
  ApplicationRef,
  DOCUMENT,
  DestroyRef,
  Injectable,
  computed,
  inject,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { SwUpdate, VersionReadyEvent } from '@angular/service-worker';
import { filter, first, switchMap, timer } from 'rxjs';

const CHECK_INTERVAL_MS = 6 * 60 * 60 * 1000;

@Injectable({ providedIn: 'root' })
export class PwaUpdateService {
  private readonly swUpdate = inject(SwUpdate);
  private readonly document = inject(DOCUMENT);

  private readonly versionReady = signal(false);
  private readonly dismissed = signal(false);
  private readonly unrecoverable = signal(false);

  readonly updateAvailable = computed(() => this.versionReady() && !this.dismissed());
  readonly reloadRequired = this.unrecoverable.asReadonly();

  constructor() {
    if (!this.swUpdate.isEnabled) {
      return;
    }

    const destroyRef = inject(DestroyRef);

    this.swUpdate.versionUpdates
      .pipe(
        filter((event): event is VersionReadyEvent => event.type === 'VERSION_READY'),
        takeUntilDestroyed(destroyRef),
      )
      .subscribe(() => {
        this.versionReady.set(true);
        this.dismissed.set(false);
      });

    this.swUpdate.unrecoverable
      .pipe(takeUntilDestroyed(destroyRef))
      .subscribe(() => this.unrecoverable.set(true));

    inject(ApplicationRef)
      .isStable.pipe(
        first((stable) => stable),
        switchMap(() => timer(0, CHECK_INTERVAL_MS)),
        takeUntilDestroyed(destroyRef),
      )
      .subscribe(() => void this.checkForUpdate());
  }

  dismiss(): void {
    this.dismissed.set(true);
  }

  async applyUpdate(): Promise<void> {
    try {
      await this.swUpdate.activateUpdate();
    } catch {
      // Reloading still loads the newest version the service worker has.
    }

    this.reload();
  }

  reload(): void {
    this.document.location.reload();
  }

  private async checkForUpdate(): Promise<void> {
    try {
      await this.swUpdate.checkForUpdate();
    } catch {
      // Offline or the service worker is not ready yet: try again on the next check.
    }

    this.dismissed.set(false);
  }
}
