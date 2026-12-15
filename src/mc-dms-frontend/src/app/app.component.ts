import { Component, ChangeDetectionStrategy, OnInit, inject } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { IdleTimeoutService } from './core/services';

@Component({
  selector: 'app-root',
  standalone: true,
  imports: [RouterOutlet],
  template: `<router-outlet />`,
  changeDetection: ChangeDetectionStrategy.Eager,
  styles: [`:host { display: block; height: 100%; }`],
})
export class AppComponent implements OnInit {
  title = 'Nahar Developers DMS';
  private readonly idleTimeoutService = inject(IdleTimeoutService);

  ngOnInit(): void {
    this.idleTimeoutService.init();
  }
}
