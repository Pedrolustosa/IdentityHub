import { ChangeDetectionStrategy, Component, DestroyRef, ElementRef, inject, signal, viewChild } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { TranslatePipe, TranslateService } from '@ngx-translate/core';
import { finalize } from 'rxjs';
import { AuthService } from '../../../core/services/auth.service';
import { AvatarService } from '../../../core/services/avatar.service';
import { getErrorMessage } from '../../../core/utils/api-error';
import { AvatarComponent } from '../../../shared/avatar/avatar.component';
import { ConfirmDialogComponent } from '../../../shared/confirm-dialog/confirm-dialog.component';

const ACCEPTED_TYPES = ['image/png', 'image/jpeg', 'image/webp'];
const MAX_INPUT_BYTES = 10 * 1024 * 1024;
const OUTPUT_SIZE = 256;

interface Preview {
  blob: Blob;
  url: string;
}

@Component({
  selector: 'app-avatar-editor',
  imports: [TranslatePipe, AvatarComponent, ConfirmDialogComponent],
  templateUrl: './avatar-editor.component.html',
  styleUrl: './avatar-editor.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AvatarEditorComponent {
  private readonly auth = inject(AuthService);
  private readonly avatars = inject(AvatarService);
  private readonly translate = inject(TranslateService);
  private readonly destroyRef = inject(DestroyRef);

  private readonly fileInput = viewChild.required<ElementRef<HTMLInputElement>>('fileInput');

  protected readonly user = this.auth.currentUser;
  protected readonly preview = signal<Preview | null>(null);
  protected readonly busy = signal(false);
  protected readonly processing = signal(false);
  protected readonly confirmingRemove = signal(false);
  protected readonly errorKey = signal<string | null>(null);
  protected readonly errorMessage = signal<string | null>(null);
  protected readonly successKey = signal<string | null>(null);

  constructor() {
    this.destroyRef.onDestroy(() => this.clearPreview());
  }

  protected choose(): void {
    this.fileInput().nativeElement.click();
  }

  protected async onFileSelected(event: Event): Promise<void> {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    input.value = '';

    if (!file) {
      return;
    }

    this.resetMessages();

    if (!ACCEPTED_TYPES.includes(file.type)) {
      this.errorKey.set('profile.avatar.invalidType');
      return;
    }

    if (file.size === 0 || file.size > MAX_INPUT_BYTES) {
      this.errorKey.set(file.size === 0 ? 'profile.avatar.unreadable' : 'profile.avatar.tooLarge');
      return;
    }

    this.processing.set(true);

    try {
      const blob = await this.resize(file);
      this.clearPreview();
      this.preview.set({ blob, url: URL.createObjectURL(blob) });
    } catch {
      this.errorKey.set('profile.avatar.unreadable');
    } finally {
      this.processing.set(false);
    }
  }

  protected cancel(): void {
    this.clearPreview();
    this.resetMessages();
  }

  protected save(): void {
    const preview = this.preview();

    if (!preview || this.busy()) {
      return;
    }

    this.resetMessages();
    this.busy.set(true);

    this.avatars
      .upload(preview.blob)
      .pipe(
        finalize(() => this.busy.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (user) => {
          this.avatars.invalidate(user.id);
          this.auth.setUser(user);
          this.clearPreview();
          this.successKey.set('profile.avatar.saved');
        },
        error: (error) => this.errorMessage.set(getErrorMessage(error, this.translate)),
      });
  }

  protected remove(): void {
    const current = this.user();

    if (!current || this.busy()) {
      return;
    }

    this.resetMessages();
    this.busy.set(true);

    this.avatars
      .remove()
      .pipe(
        finalize(() => {
          this.busy.set(false);
          this.confirmingRemove.set(false);
        }),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: () => {
          this.avatars.invalidate(current.id);
          this.auth.setUser({ ...current, hasAvatar: false, avatarVersion: null });
          this.successKey.set('profile.avatar.removed');
        },
        error: (error) => this.errorMessage.set(getErrorMessage(error, this.translate)),
      });
  }

  private async resize(file: File): Promise<Blob> {
    const bitmap = await createImageBitmap(file);

    try {
      const side = Math.min(bitmap.width, bitmap.height);

      if (side === 0) {
        throw new Error('Empty image');
      }

      const canvas = document.createElement('canvas');
      canvas.width = OUTPUT_SIZE;
      canvas.height = OUTPUT_SIZE;

      const context = canvas.getContext('2d');

      if (!context) {
        throw new Error('Canvas unavailable');
      }

      context.fillStyle = '#ffffff';
      context.fillRect(0, 0, OUTPUT_SIZE, OUTPUT_SIZE);
      context.imageSmoothingQuality = 'high';
      context.drawImage(
        bitmap,
        (bitmap.width - side) / 2,
        (bitmap.height - side) / 2,
        side,
        side,
        0,
        0,
        OUTPUT_SIZE,
        OUTPUT_SIZE,
      );

      const webp = await this.toBlob(canvas, 'image/webp');

      if (webp?.type === 'image/webp') {
        return webp;
      }

      const jpeg = await this.toBlob(canvas, 'image/jpeg');

      if (!jpeg) {
        throw new Error('Encoding failed');
      }

      return jpeg;
    } finally {
      bitmap.close();
    }
  }

  private toBlob(canvas: HTMLCanvasElement, type: string): Promise<Blob | null> {
    return new Promise((resolve) => canvas.toBlob(resolve, type, 0.9));
  }

  private clearPreview(): void {
    const preview = this.preview();

    if (preview) {
      URL.revokeObjectURL(preview.url);
      this.preview.set(null);
    }
  }

  private resetMessages(): void {
    this.errorKey.set(null);
    this.errorMessage.set(null);
    this.successKey.set(null);
  }
}
