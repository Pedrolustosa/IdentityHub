import { DestroyRef, Injectable, inject, signal } from '@angular/core';

@Injectable({ providedIn: 'root' })
export class InstallPromptService {
  private deferredPrompt: BeforeInstallPromptEvent | null = null;
  private readonly available = signal(false);

  readonly canInstall = this.available.asReadonly();

  constructor() {
    const onPrompt = (event: BeforeInstallPromptEvent): void => {
      event.preventDefault();
      this.deferredPrompt = event;
      this.available.set(true);
    };
    const onInstalled = (): void => this.clear();

    window.addEventListener('beforeinstallprompt', onPrompt);
    window.addEventListener('appinstalled', onInstalled);

    inject(DestroyRef).onDestroy(() => {
      window.removeEventListener('beforeinstallprompt', onPrompt);
      window.removeEventListener('appinstalled', onInstalled);
    });
  }

  async install(): Promise<void> {
    const prompt = this.deferredPrompt;

    if (!prompt) {
      return;
    }

    this.clear();
    await prompt.prompt();
  }

  private clear(): void {
    this.deferredPrompt = null;
    this.available.set(false);
  }
}
