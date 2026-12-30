import { Injectable, effect, signal } from '@angular/core';
import { readStorage, writeStorage } from '../utils/browser-storage';

export type AppTheme = 'light' | 'dark';

const STORAGE_KEY = 'identityhub.theme';
const DARK_QUERY = '(prefers-color-scheme: dark)';

function getStoredTheme(): AppTheme | null {
  const saved = readStorage(STORAGE_KEY);
  return saved === 'light' || saved === 'dark' ? saved : null;
}

export function getInitialTheme(): AppTheme {
  return getStoredTheme() ?? (window.matchMedia(DARK_QUERY).matches ? 'dark' : 'light');
}

export function applyTheme(theme: AppTheme): void {
  const root = document.documentElement;
  root.classList.toggle('dark', theme === 'dark');
  root.style.colorScheme = theme;
}

@Injectable({ providedIn: 'root' })
export class ThemeService {
  private readonly theme = signal<AppTheme>(getInitialTheme());

  readonly current = this.theme.asReadonly();

  constructor() {
    effect(() => applyTheme(this.theme()));

    window.matchMedia(DARK_QUERY).addEventListener('change', (event) => {
      if (!getStoredTheme()) {
        this.theme.set(event.matches ? 'dark' : 'light');
      }
    });
  }

  toggle(): void {
    const next: AppTheme = this.theme() === 'dark' ? 'light' : 'dark';
    writeStorage(STORAGE_KEY, next);
    this.theme.set(next);
  }
}
