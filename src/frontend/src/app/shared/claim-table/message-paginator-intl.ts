import { Injectable, effect, inject } from '@angular/core';
import { MatPaginatorIntl } from '@angular/material/paginator';
import { MessageService } from '../../core/i18n/message.service';

/**
 * `MatPaginator` texts from the catalogue (H52: no hard-coded display text; Angular Material's
 * built-in English labels are replaced). Provided by `ClaimTableComponent`. Re-emits `changes` when
 * the page language changes, so the paginator re-renders its labels.
 */
@Injectable()
export class MessagePaginatorIntl extends MatPaginatorIntl {
  private readonly m = inject(MessageService);

  constructor() {
    super();
    this.applyLabels();
    // Read the catalogue so that a language change applies the labels again.
    effect(() => {
      this.m.catalogue();
      this.applyLabels();
      this.changes.next();
    });
  }

  private applyLabels(): void {
    this.itemsPerPageLabel = this.m.t('common.paginator.itemsPerPage');
    this.firstPageLabel = this.m.t('common.paginator.firstPage');
    this.previousPageLabel = this.m.t('common.paginator.previousPage');
    this.nextPageLabel = this.m.t('common.paginator.nextPage');
    this.lastPageLabel = this.m.t('common.paginator.lastPage');
  }

  /** "1–25 of 60" (0-based `page` as `MatPaginator` reports it); "0 of 0" for an empty list. */
  override getRangeLabel = (page: number, pageSize: number, length: number): string => {
    if (length === 0 || pageSize === 0) return this.m.t('common.paginator.rangeEmpty', { total: length });
    const start = page * pageSize + 1;
    const end = Math.min(start + pageSize - 1, length);
    return this.m.t('common.paginator.range', { start, end, total: length });
  };
}
