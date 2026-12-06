import { DatePipe } from '@angular/common';
import { httpResource } from '@angular/common/http';
import { ChangeDetectionStrategy, Component } from '@angular/core';

import { Dashboard } from './dashboard.models';
import { PartStatsWidgets } from './part-stats/part-stats';

/** Pagina di benvenuto con i widget della dashboard. */
@Component({
  selector: 'bm-home',
  imports: [DatePipe, PartStatsWidgets],
  templateUrl: './home.html',
  styleUrl: './home.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Home {
  protected readonly dashboard = httpResource<Dashboard>(() => '/api/dashboard');
}
