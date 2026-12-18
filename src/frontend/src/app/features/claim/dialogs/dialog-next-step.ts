import { Injector } from '@angular/core';
import { MatDialog, MatDialogRef } from '@angular/material/dialog';
import { ClaimDialogResult, DialogNextStep, isDialogNextStep } from './claim-command-dialog';
import { SetReserveDialogComponent } from './set-reserve-dialog.component';
import { TakeOverDialogComponent } from './take-over-dialog.component';

/**
 * The one next-step handler (T9.14 review R1-2, R2-3; code audit T9.14 F1, F2). Every opener calls it,
 * and only it, when a claim dialog closes with a `DialogNextStep`:
 * `if (isDialogNextStep(result)) openNextStep(this.dialog, this.injector, result)`.
 *
 * - `TakeOver` opens D-08 (`TakeOverDialogComponent.open`) with the opener's injector; `SetReserve`
 *   opens D-09 (`SetReserveDialogComponent.open`) on the step's cost type (T9.16.1).
 * - Chains are followed here: it subscribes to `afterClosed()` of the dialog it opens and calls itself
 *   again on a further `DialogNextStep`, so openers handle only the first result.
 * - `onOpened` (code audit T9.14a item 10, "Focus on chained dialogs") is called for every dialog it
 *   opens, chained ones included; an opener passes its focus-only close handler through it, so ui-spec
 *   §5 also holds after a next-step dialog.
 *
 * It lives in its own file, not in `claim-command-dialog.ts`, because it imports dialogs that extend
 * the base (a circular module import there).
 */
export function openNextStep(
  dialog: MatDialog,
  injector: Injector,
  step: DialogNextStep,
  onOpened?: (ref: MatDialogRef<unknown, ClaimDialogResult>) => void,
): MatDialogRef<unknown, ClaimDialogResult> {
  const ref = open(dialog, injector, step);
  onOpened?.(ref);
  ref.afterClosed().subscribe((result) => {
    if (isDialogNextStep(result)) openNextStep(dialog, injector, result, onOpened);
  });
  return ref;
}

function open(dialog: MatDialog, injector: Injector, step: DialogNextStep): MatDialogRef<unknown, ClaimDialogResult> {
  switch (step.next) {
    case 'TakeOver':
      return TakeOverDialogComponent.open(dialog, { injector });
    case 'SetReserve':
      return SetReserveDialogComponent.open(dialog, { injector, costType: step.costType });
  }
}
