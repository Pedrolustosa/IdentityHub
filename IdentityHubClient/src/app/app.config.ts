import {
  ApplicationConfig,
  inject,
  isDevMode,
  provideAppInitializer,
  provideBrowserGlobalErrorListeners,
} from '@angular/core';
import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { provideRouter } from '@angular/router';
import { provideServiceWorker } from '@angular/service-worker';
import { provideTranslateService } from '@ngx-translate/core';
import { provideTranslateHttpLoader } from '@ngx-translate/http-loader';
import { provideToastr } from 'ngx-toastr';
import { routes } from './app.routes';
import { authInterceptor } from './core/interceptors/auth.interceptor';
import { AppConfigService } from './core/services/app-config.service';
import { AuthService } from './core/services/auth.service';
import { getInitialLanguage } from './core/services/language.service';

const prefersReducedMotion = window.matchMedia('(prefers-reduced-motion: reduce)').matches;

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideAppInitializer(async () => {
      const auth = inject(AuthService);
      await inject(AppConfigService).load();
      auth.restoreSession();
    }),
    provideRouter(routes),
    provideHttpClient(withInterceptors([authInterceptor])),
    provideTranslateService({
      loader: provideTranslateHttpLoader({ prefix: '/i18n/', suffix: '.json' }),
      lang: getInitialLanguage(),
      fallbackLang: 'en',
    }),
    provideToastr({
      positionClass: 'toast-top-right',
      timeOut: 4000,
      extendedTimeOut: 2000,
      progressBar: true,
      closeButton: true,
      preventDuplicates: true,
      countDuplicates: true,
      maxOpened: 4,
      autoDismiss: true,
      newestOnTop: true,
      tapToDismiss: true,
      enableHtml: false,
      easeTime: prefersReducedMotion ? 0 : 300,
    }),
    provideServiceWorker('ngsw-worker.js', {
      enabled: !isDevMode(),
      registrationStrategy: 'registerWhenStable:30000',
    }),
  ],
};
