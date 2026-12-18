import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Quality } from '../../../core/models/api.models';
import { DASHBOARD } from '../../../testing/dashboard-fixtures';
import { QualityTileComponent } from './quality-tile.component';

const many: Quality = {
  ...DASHBOARD.quality,
  reopenTotal: 7,
  reopens: Array.from({ length: 7 }, (_, i) => ({
    claimNumber: `UK-MOT-0001${i}0`, reopenedAt: `2026-12-${String(12 - i).padStart(2, '0')}T09:00:00Z`, reason: `Reason ${i}`,
  })),
};

@Component({ imports: [QualityTileComponent], template: `<app-quality-tile [quality]="quality" periodRange="period" />` })
class Host {
  quality = many;
}

describe('QualityTileComponent (AC-65.9..AC-65.12)', () => {
  it('shows the 5 newest reopens and expands the rest in place with aria-expanded', async () => {
    TestBed.configureTestingModule({ providers: [provideRouter([])] });
    const fixture = TestBed.createComponent(Host);
    await fixture.whenStable();
    const root = fixture.nativeElement as HTMLElement;
    expect(root.querySelectorAll('.py-reopens li')).toHaveLength(5);
    const button = root.querySelector<HTMLButtonElement>('button');
    expect(button?.textContent?.trim()).toBe('Show all 7 reopens');
    expect(button?.getAttribute('aria-expanded')).toBe('false');
    button?.click();
    fixture.detectChanges();
    expect(root.querySelectorAll('.py-reopens li')).toHaveLength(7);
    expect(root.querySelector('button')?.getAttribute('aria-expanded')).toBe('true');
  });

  it('shows each reopen with its claim link, date and the reason as typed', async () => {
    TestBed.configureTestingModule({ providers: [provideRouter([])] });
    const fixture = TestBed.createComponent(Host);
    await fixture.whenStable();
    const first = (fixture.nativeElement as HTMLElement).querySelector('.py-reopens li');
    expect(first?.querySelector('a')?.getAttribute('href')).toBe('/claims/UK-MOT-000100');
    expect(first?.querySelector('a')?.textContent?.trim()).toBe('UK-MOT-000100 · 12 Dec 2026');
    expect(first?.querySelector('.py-reopens__reason')?.textContent?.trim()).toBe('Reason 0');
  });
});
