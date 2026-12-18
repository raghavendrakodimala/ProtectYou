import { ChangeDetectionStrategy, Component, inject, output, signal } from '@angular/core';
import { MatIconButton } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MessageService } from '../i18n/message.service';

/** The claim number as the server matches it (LD-01 `ClaimNumber.Normalize`: trimmed, upper case). */
export function normalizeClaimNumber(raw: string): string {
  return raw.trim().toUpperCase();
}

let nextId = 0;

/**
 * Find claim by number (design: Angular "Components" `ClaimSearchComponent`, "Routes and guards";
 * ui-spec S-07, §9.7; US-12, FR-11). A `role="search"` landmark with the visible label
 * "Find claim" to the left of the input; the input's accessible name is "Find claim by number" and
 * the placeholder only shows the format. Enter or the search button emits `claimSearch` (not `search`, which would also catch the input's native bubbling DOM event) with the
 * normalized number; an empty entry emits nothing. The shell navigates to `/claims/{normalized}`;
 * a 404 there renders S-12 from the number, never from the server's `detail`.
 */
@Component({
  selector: 'app-claim-search',
  standalone: true,
  imports: [MatFormFieldModule, MatInputModule, MatIconButton, MatIconModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <form role="search" class="py-claim-search" (submit)="submit($event)">
      <label class="py-claim-search__label" [id]="labelId" [for]="inputId">{{ m.t('shell.search.label') }}</label>
      <mat-form-field class="py-claim-search__field" appearance="outline" subscriptSizing="dynamic">
        <input
          matInput
          type="search"
          autocomplete="off"
          [id]="inputId"
          [attr.aria-label]="m.t('shell.search.inputLabel')"
          [placeholder]="m.t('shell.search.placeholder')"
          [value]="value()"
          (input)="onInput($event)"
        />
        <button mat-icon-button matSuffix type="submit" [attr.aria-labelledby]="labelId">
          <mat-icon aria-hidden="true">search</mat-icon>
        </button>
      </mat-form-field>
    </form>
  `,
  styles: `
    .py-claim-search {
      display: flex;
      align-items: center;
      gap: 8px;
    }

    .py-claim-search__label {
      font: var(--mat-sys-label-large);
      white-space: nowrap;
    }

    .py-claim-search__field {
      flex: 0 1 18rem;
      min-width: 0;
    }
  `,
})
export class ClaimSearchComponent {
  protected readonly m = inject(MessageService);

  protected readonly inputId = `py-claim-search-${++nextId}`;
  protected readonly labelId = `${this.inputId}-label`;
  protected readonly value = signal('');

  /** The normalized claim number the user asked for. */
  readonly claimSearch = output<string>();

  protected onInput(event: Event): void {
    this.value.set((event.target as HTMLInputElement).value);
  }

  protected submit(event: Event): void {
    event.preventDefault();
    const claimNumber = normalizeClaimNumber(this.value());
    if (claimNumber.length > 0) this.claimSearch.emit(claimNumber);
  }
}
