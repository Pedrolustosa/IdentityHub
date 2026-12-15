import { TestBed } from '@angular/core/testing';
import { useTestEnvironment } from '../../../testing/test-base';
import { InstallPromptService } from './install-prompt.service';

describe('InstallPromptService', () => {
  useTestEnvironment();

  let service: InstallPromptService;

  beforeEach(() => {
    service = TestBed.inject(InstallPromptService);
  });

  function offerInstallation(outcome: 'accepted' | 'dismissed' = 'accepted') {
    const prompt = vi.fn().mockResolvedValue(undefined);
    const event = Object.assign(new Event('beforeinstallprompt', { cancelable: true }), {
      platforms: ['web'],
      userChoice: Promise.resolve({ outcome, platform: 'web' }),
      prompt,
    });
    window.dispatchEvent(event);
    return { event, prompt };
  }

  it('initially_IsNotAvailable', () => {
    expect(service.canInstall()).toBe(false);
  });

  it('beforeInstallPrompt_IsCapturedAndExposed', () => {
    const { event, prompt } = offerInstallation();

    expect(event.defaultPrevented).toBe(true);
    expect(service.canInstall()).toBe(true);
    expect(prompt).not.toHaveBeenCalled();
  });

  it.each(['accepted', 'dismissed'] as const)(
    'install_WhenThePromptIs %s_PromptsOnceAndClears',
    async (outcome) => {
      const { prompt } = offerInstallation(outcome);

      await service.install();
      await service.install();

      expect(prompt).toHaveBeenCalledOnce();
      expect(service.canInstall()).toBe(false);
    },
  );

  it('appInstalled_ClearsTheAvailability', async () => {
    const { prompt } = offerInstallation();

    window.dispatchEvent(new Event('appinstalled'));
    await service.install();

    expect(service.canInstall()).toBe(false);
    expect(prompt).not.toHaveBeenCalled();
  });
});
