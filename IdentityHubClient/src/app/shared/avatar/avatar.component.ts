import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  input,
  signal,
} from '@angular/core';
import { AvatarService } from '../../core/services/avatar.service';

export type AvatarSize = 'sm' | 'md' | 'lg';

const PALETTE = [
  'bg-indigo-600',
  'bg-emerald-700',
  'bg-sky-700',
  'bg-rose-700',
  'bg-amber-700',
  'bg-violet-600',
  'bg-teal-700',
  'bg-fuchsia-700',
  'bg-cyan-700',
  'bg-slate-600',
];

const SIZES: Record<AvatarSize, string> = {
  sm: 'h-8 w-8 text-xs',
  md: 'h-10 w-10 text-sm',
  lg: 'h-24 w-24 text-2xl',
};

@Component({
  selector: 'app-avatar',
  templateUrl: './avatar.component.html',
  styleUrl: './avatar.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AvatarComponent {
  private readonly avatars = inject(AvatarService);

  readonly userId = input.required<string>();
  readonly name = input.required<string>();
  readonly hasAvatar = input(false);
  readonly version = input<number | null>(null);
  readonly size = input<AvatarSize>('md');

  protected readonly url = signal<string | null>(null);

  protected readonly initials = computed(() =>
    this.name()
      .split(' ')
      .filter(Boolean)
      .slice(0, 2)
      .map((part) => part[0].toUpperCase())
      .join(''),
  );

  protected readonly classes = computed(() => {
    const name = this.name();
    let hash = 0;

    for (let index = 0; index < name.length; index++) {
      hash = (hash * 31 + name.charCodeAt(index)) | 0;
    }

    return `${SIZES[this.size()]} ${PALETTE[Math.abs(hash) % PALETTE.length]}`;
  });

  constructor() {
    effect((onCleanup) => {
      const userId = this.userId();
      const version = this.version();
      const hasAvatar = this.hasAvatar();

      this.url.set(null);

      if (!hasAvatar) {
        return;
      }

      let created: string | null = null;
      const subscription = this.avatars.get(userId, version).subscribe({
        next: (url) => {
          created = url;
          this.url.set(url);
        },
        error: () => this.url.set(null),
      });

      onCleanup(() => {
        subscription.unsubscribe();

        if (created) {
          URL.revokeObjectURL(created);
        }
      });
    });
  }

  protected onError(): void {
    this.url.set(null);
  }
}
