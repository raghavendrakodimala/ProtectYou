import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Location } from '@angular/common';
import { Router, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { routes } from '../../app.routes';
import { ForbiddenPageComponent } from './forbidden-page.component';
import { NotFoundPageComponent } from './not-found-page.component';

@Component({
  standalone: true,
  imports: [NotFoundPageComponent],
  template: '<app-not-found-page [claimNumber]="claimNumber()" />',
})
class NotFoundHost {
  readonly claimNumber = signal<string | undefined>('US-PRP-999999');
}

@Component({ selector: 'app-blank', template: '' })
class Blank {}

describe('NotFoundPageComponent (S-12, AC-12.3)', () => {
  beforeEach(() => TestBed.configureTestingModule({ providers: [provideRouter([])] }));

  it('builds the message from the typed number with mirror.CLAIM_NOT_FOUND.Detail, never from a server detail', async () => {
    const fixture = TestBed.createComponent(NotFoundHost);
    await fixture.whenStable();
    const root = fixture.nativeElement as HTMLElement;
    expect(root.querySelector('h1')?.textContent?.trim()).toBe('No claim has the number US-PRP-999999.');
    fixture.componentInstance.claimNumber.set('uk-mot-1');
    await fixture.whenStable();
    expect(root.querySelector('h1')?.textContent?.trim()).toBe('No claim has the number uk-mot-1.');
  });

  it('offers "Back to the previous list", which goes back in history', async () => {
    const fixture = TestBed.createComponent(NotFoundHost);
    await fixture.whenStable();
    const back = vi.spyOn(TestBed.inject(Location), 'back').mockImplementation(() => undefined);
    const button = (fixture.nativeElement as HTMLElement).querySelector('button')!;
    expect(button.textContent?.trim()).toBe('Back to the previous list');
    button.click();
    expect(back).toHaveBeenCalledTimes(1);
  });

  it('without a claim number (the ** route) shows "There is no page at this address." and "Go to my start page" (G1)', async () => {
    const fixture = TestBed.createComponent(NotFoundHost);
    fixture.componentInstance.claimNumber.set(undefined);
    await fixture.whenStable();
    const root = fixture.nativeElement as HTMLElement;
    expect(root.querySelector('h1')?.textContent?.trim()).toBe('There is no page at this address.');
    expect(root.querySelector('button')).toBeNull();
    const link = root.querySelector('a')!;
    expect(link.textContent?.trim()).toBe('Go to my start page');
    expect(link.getAttribute('href')).toBe('/');
  });
});

describe('ForbiddenPageComponent (S-12, AC-04.2, AC-65.3)', () => {
  beforeEach(() =>
    TestBed.configureTestingModule({
      providers: [
        provideRouter([
          { path: 'forbidden', component: ForbiddenPageComponent },
          { path: '', component: Blank },
        ]),
      ],
    }));

  it.each([
    ['mirror.ROLE_NOT_PERMITTED.Detail', 'Claims Managers have view-only access.'],
    ['mirror.MANAGER_ONLY.Detail', 'This page is for the Claims Manager.'],
  ])('shows the notice %s carried in navigation state', async (notice, text) => {
    const harness = await RouterTestingHarness.create();
    await TestBed.inject(Router).navigateByUrl('/forbidden', { state: { notice } });
    await harness.fixture.whenStable();
    expect(harness.routeNativeElement?.querySelector('h1')?.textContent?.trim()).toBe(text);
  });

  it('ignores text or an unlisted key in navigation state and shows the direct-open text', async () => {
    const harness = await RouterTestingHarness.create();
    await TestBed.inject(Router).navigateByUrl('/forbidden', { state: { notice: 'Injected text' } });
    await harness.fixture.whenStable();
    expect(harness.routeNativeElement?.querySelector('h1')?.textContent?.trim())
      .toBe('This page is not available for your role.');
  });

  it('opened directly (no notice) shows "This page is not available for your role." (G2)', async () => {
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/forbidden');
    expect(harness.routeNativeElement?.querySelector('h1')?.textContent?.trim())
      .toBe('This page is not available for your role.');
  });

  it('offers "Go to my start page" (the start route)', async () => {
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/forbidden');
    const link = harness.routeNativeElement!.querySelector('a')!;
    expect(link.textContent?.trim()).toBe('Go to my start page');
    expect(link.getAttribute('href')).toBe('/');
  });
});

describe('app routes: system pages inside the shell (design: Angular "Routes and guards")', () => {
  beforeEach(() => {
    sessionStorage.clear();
    TestBed.configureTestingModule({ providers: [provideRouter(routes)] });
  });

  it('renders /forbidden inside the shell', async () => {
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/forbidden');
    const shell = harness.fixture.nativeElement.querySelector('app-shell') as HTMLElement;
    expect(shell.querySelector('main app-forbidden-page')).not.toBeNull();
  });

  it('renders an unknown path with NotFoundPageComponent inside the shell (**)', async () => {
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/no/such/page');
    const shell = harness.fixture.nativeElement.querySelector('app-shell') as HTMLElement;
    expect(shell.querySelector('main app-not-found-page h1')?.textContent?.trim()).toBe('There is no page at this address.');
    expect(TestBed.inject(Router).url).toBe('/no/such/page');
  });

  it('renders /sign-in outside the shell', async () => {
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/sign-in');
    expect(harness.fixture.nativeElement.querySelector('app-shell')).toBeNull();
    expect(harness.fixture.nativeElement.querySelector('app-login-page')).not.toBeNull();
  });
});
