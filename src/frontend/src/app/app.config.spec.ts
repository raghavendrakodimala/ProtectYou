import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { MAT_DIALOG_DEFAULT_OPTIONS, MatDialogConfig } from '@angular/material/dialog';
import { Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { appConfig } from './app.config';

/** A routed component with one path-parameter input and one query-parameter input. */
@Component({
  selector: 'app-input-binding-probe',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: '',
})
class InputBindingProbe {
  readonly claimNumber = input<string | undefined>(undefined);
  readonly market = input<string | undefined>(undefined);
}

/**
 * The application's router providers bind route and query parameters to component inputs
 * (code audit T9.09 and T9.11, B1): the claim page's `claimNumber` and the list filters and page
 * (A-T9.11 G3) depend on `withComponentInputBinding()` in `appConfig`.
 */
describe('appConfig router (B1)', () => {
  let harness: RouterTestingHarness;

  beforeEach(async () => {
    TestBed.configureTestingModule({ providers: [...appConfig.providers] });
    // The app routes stay registered; the probe route is put first so it matches before them.
    const router = TestBed.inject(Router);
    router.resetConfig([{ path: 'probe/:claimNumber', component: InputBindingProbe }, ...router.config]);
    harness = await RouterTestingHarness.create();
  });

  it('binds a path parameter and a query parameter to component inputs', async () => {
    const probe = await harness.navigateByUrl('/probe/UK-MOT-000123?market=UK', InputBindingProbe);
    expect(probe.claimNumber()).toBe('UK-MOT-000123');
    expect(probe.market()).toBe('UK');
  });

  it('updates the bound query input when only the query changes', async () => {
    const probe = await harness.navigateByUrl('/probe/UK-MOT-000123?market=UK', InputBindingProbe);
    const same = await harness.navigateByUrl('/probe/UK-MOT-000123?market=IE', InputBindingProbe);
    expect(same).toBe(probe);
    expect(probe.market()).toBe('IE');
  });

  it('leaves an input unset when its parameter is absent', async () => {
    const probe = await harness.navigateByUrl('/probe/IE-MOT-000170', InputBindingProbe);
    expect(probe.claimNumber()).toBe('IE-MOT-000170');
    expect(probe.market()).toBeUndefined();
  });
});

/**
 * M-01 (ui-spec §8.8, §9.2; T9.19): focus moves into a dialog at once, never after the animation, and
 * Material's own dialog transition runs 200 ms in and 150 ms out; every other option keeps Material's default.
 */
describe('appConfig dialog defaults (M-01)', () => {
  it('undelays the focus trap, times the transition and keeps the other Material defaults', () => {
    TestBed.configureTestingModule({ providers: [...appConfig.providers] });
    const defaults = TestBed.inject(MAT_DIALOG_DEFAULT_OPTIONS) as MatDialogConfig;
    expect(defaults.delayFocusTrap).toBe(false);
    expect(defaults.enterAnimationDuration).toBe(200);
    expect(defaults.exitAnimationDuration).toBe(150);
    const material = new MatDialogConfig();
    expect(defaults.role).toBe(material.role);
    expect(defaults.hasBackdrop).toBe(material.hasBackdrop);
    expect(defaults.autoFocus).toBe(material.autoFocus);
    expect(defaults.restoreFocus).toBe(material.restoreFocus);
    expect(defaults.closeOnNavigation).toBe(material.closeOnNavigation);
  });
});
