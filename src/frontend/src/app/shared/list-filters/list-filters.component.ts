import { ChangeDetectionStrategy, Component, inject, input, output } from '@angular/core';
import { MatButton } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatSelectModule } from '@angular/material/select';
import { MessageService } from '../../core/i18n/message.service';
import { ClaimStatus, UserRef } from '../../core/models/api.models';

/** A filter a list can offer (FR-12, FR-103). */
export type ListFilterField = 'status' | 'market' | 'assignee';

/** The current filter values; `null` means "All". */
export interface ListFilterValue {
  readonly status: ClaimStatus | null;
  readonly market: string | null;
  readonly assigneeId: string | null;
}

export const NO_FILTERS: ListFilterValue = { status: null, market: null, assigneeId: null };

/**
 * List filters (design: Angular "Components" `ListFiltersComponent`; ui-spec S-03 "Filters", S-05a,
 * S-06, §9.2; US-08, FR-12, FR-103).
 *
 * Presentational: the page says which filters to show and passes their options (statuses, market
 * codes, adjusters) and the current values; every change, and "Clear filters", emits the whole new
 * value through `filtersChange`. Each filter is a single-choice `mat-select` with a visible label
 * and an "All" option (value `null`, selectable and shown as the current choice). Market codes are shown as configured (UK, IE, …).
 */
@Component({
  selector: 'app-list-filters',
  standalone: true,
  imports: [MatFormFieldModule, MatSelectModule, MatButton],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="py-list-filters py-density-compact">
      @if (shows('status')) {
        <mat-form-field appearance="outline" subscriptSizing="dynamic">
          <mat-label>{{ m.t('common.listFilters.status') }}</mat-label>
          <mat-select canSelectNullableOptions [value]="value().status" (valueChange)="change({ status: $event })">
            <mat-option [value]="null">{{ m.t('common.listFilters.all') }}</mat-option>
            @for (status of statusOptions(); track status) {
              <mat-option [value]="status">{{ m.enumLabel('claimStatus', status) }}</mat-option>
            }
          </mat-select>
        </mat-form-field>
      }
      @if (shows('market')) {
        <mat-form-field appearance="outline" subscriptSizing="dynamic">
          <mat-label>{{ m.t('common.listFilters.market') }}</mat-label>
          <mat-select canSelectNullableOptions [value]="value().market" (valueChange)="change({ market: $event })">
            <mat-option [value]="null">{{ m.t('common.listFilters.all') }}</mat-option>
            @for (market of marketOptions(); track market) {
              <mat-option [value]="market">{{ market }}</mat-option>
            }
          </mat-select>
        </mat-form-field>
      }
      @if (shows('assignee')) {
        <mat-form-field appearance="outline" subscriptSizing="dynamic">
          <mat-label>{{ m.t('common.listFilters.assignee') }}</mat-label>
          <mat-select canSelectNullableOptions [value]="value().assigneeId" (valueChange)="change({ assigneeId: $event })">
            <mat-option [value]="null">{{ m.t('common.listFilters.all') }}</mat-option>
            @for (assignee of assigneeOptions(); track assignee.id) {
              <mat-option [value]="assignee.id">{{ assignee.displayName }}</mat-option>
            }
          </mat-select>
        </mat-form-field>
      }
      <button mat-button type="button" (click)="clear()">
        {{ m.t('common.listFilters.clear') }}
      </button>
    </div>
  `,
  styles: `
    .py-list-filters {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      gap: 8px 16px;
    }

    mat-form-field {
      min-width: 160px;
    }
  `,
})
export class ListFiltersComponent {
  protected readonly m = inject(MessageService);

  /** Which filters this list offers, in display order (left to right). */
  readonly fields = input.required<readonly ListFilterField[]>();
  readonly value = input<ListFilterValue>(NO_FILTERS);
  readonly statusOptions = input<readonly ClaimStatus[]>([]);
  /** Market codes (from `ReferenceStore.markets`). */
  readonly marketOptions = input<readonly string[]>([]);
  /** Adjusters (from `ReferenceStore` E03 `adjusters`). */
  readonly assigneeOptions = input<readonly UserRef[]>([]);

  readonly filtersChange = output<ListFilterValue>();

  protected shows(field: ListFilterField): boolean {
    return this.fields().includes(field);
  }

  protected change(patch: Partial<ListFilterValue>): void {
    this.filtersChange.emit({ ...this.value(), ...patch });
  }

  protected clear(): void {
    this.filtersChange.emit(NO_FILTERS);
  }
}
