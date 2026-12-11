import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';

/** Pulsanti "Precedente / Successiva" con la pagina corrente. Non si mostra se c'è una sola pagina. */
@Component({
  selector: 'bm-pagination',
  template: `
    @if (totalPages() > 1) {
      <nav class="pagination" aria-label="Paginazione">
        <button type="button" class="btn btn-secondary" [disabled]="page() <= 1" (click)="pageChange.emit(page() - 1)">
          <span aria-hidden="true">←</span> Precedente
        </button>
        <span class="current">Pagina {{ page() }} di {{ totalPages() }}</span>
        <button
          type="button"
          class="btn btn-secondary"
          [disabled]="page() >= totalPages()"
          (click)="pageChange.emit(page() + 1)"
        >
          Successiva <span aria-hidden="true">→</span>
        </button>
      </nav>
    }
  `,
  styles: `
    .pagination {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      justify-content: center;
      gap: 0.75rem 1rem;
      margin-top: 1.5rem;
    }

    .current {
      font-variant-numeric: tabular-nums;
    }

    @media (max-width: 30rem) {
      .current {
        order: -1;
        flex-basis: 100%;
        text-align: center;
      }

      .btn {
        flex: 1;
      }
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Pagination {
  readonly page = input.required<number>();
  readonly totalPages = input.required<number>();
  readonly pageChange = output<number>();
}
