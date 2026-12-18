import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { apiPaths } from '../api/api-paths';
import { MessageService } from '../i18n/message.service';
import { Session } from '../models/api.models';
import { authInterceptor } from './auth.interceptor';
import { SessionStore } from './session.store';

const SESSION: Session = {
  accessToken: 'secret-token',
  expiresAt: '2999-01-01T00:00:00Z',
  user: { id: '22222222-2222-2222-2222-222222222222', username: 'adjuster.a', displayName: 'Adjuster A', role: 'Adjuster' },
};

describe('authInterceptor', () => {
  let http: HttpClient;
  let controller: HttpTestingController;

  beforeEach(() => {
    sessionStorage.clear();
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(withInterceptors([authInterceptor])),
        provideHttpClientTesting(),
      ],
    });
    http = TestBed.inject(HttpClient);
    controller = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    controller.verify();
    sessionStorage.clear();
  });

  const send = (url: string) => {
    http.get(url).subscribe({ error: () => undefined });
    return controller.expectOne(url).request;
  };

  describe('signed in', () => {
    beforeEach(() => TestBed.inject(SessionStore).signIn(SESSION));

    it.each([apiPaths.caseloadMine, apiPaths.claim('UK-MOT-000123'), '/api', `${location.origin}/api/me`])(
      'sends the bearer token and Accept-Language to the same-origin /api URL %s',
      (url) => {
        const req = send(url);
        expect(req.headers.get('Authorization')).toBe('Bearer secret-token');
        expect(req.headers.get('Accept-Language')).toBe('en');
      },
    );

    it.each([
      'https://evil.example/api/caseload/mine',
      '//evil.example/api/me',
      'http://localhost.evil.example/api/me',
      '/fonts/roboto.woff2',
      '/apix/me',
      'assets/x.json',
    ])('never sends the token or Accept-Language to %s', (url) => {
      const req = send(url);
      expect(req.headers.has('Authorization')).toBe(false);
      expect(req.headers.has('Accept-Language')).toBe(false);
    });
  });

  it('signed out: Accept-Language only, no Authorization, on same-origin /api (E01)', () => {
    const req = send(apiPaths.signIn);
    expect(req.headers.has('Authorization')).toBe(false);
    expect(req.headers.get('Accept-Language')).toBe('en');
  });

  it('Accept-Language follows MessageService.locale()', () => {
    const m = TestBed.inject(MessageService);
    const locale = vi.spyOn(m, 'locale').mockReturnValue('en');
    send(apiPaths.reference);
    expect(locale).toHaveBeenCalled();
  });
});
