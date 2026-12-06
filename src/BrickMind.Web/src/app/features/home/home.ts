import { DatePipe } from '@angular/common';
import { httpResource } from '@angular/common/http';
import { ChangeDetectionStrategy, Component } from '@angular/core';

export interface Dashboard {
  displayName: string;
  memberSinceUtc: string;
}

/** Pagina di benvenuto: qui verranno aggiunti i contatori della dashboard. */
@Component({
  selector: 'bm-home',
  imports: [DatePipe],
  templateUrl: './home.html',
  styleUrl: './home.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Home {
  protected readonly dashboard = httpResource<Dashboard>(() => '/api/dashboard');
}
