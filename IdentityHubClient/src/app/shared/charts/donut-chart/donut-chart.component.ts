import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

export interface DonutChartSegment {
  label: string;
  value: number;
  color: string;
}

const RADIUS = 40;
const CIRCUMFERENCE = 2 * Math.PI * RADIUS;

@Component({
  selector: 'app-donut-chart',
  templateUrl: './donut-chart.component.html',
  styleUrl: './donut-chart.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DonutChartComponent {
  readonly segments = input.required<DonutChartSegment[]>();
  readonly ariaLabel = input.required<string>();
  readonly centerLabel = input('');
  readonly locale = input('en-US');

  protected readonly radius = RADIUS;

  private readonly numberFormat = computed(() => new Intl.NumberFormat(this.locale()));
  private readonly percentFormat = computed(
    () => new Intl.NumberFormat(this.locale(), { style: 'percent', maximumFractionDigits: 1 }),
  );

  protected readonly total = computed(() =>
    this.segments().reduce((sum, item) => sum + Math.max(item.value, 0), 0),
  );
  protected readonly totalLabel = computed(() => this.numberFormat().format(this.total()));

  protected readonly arcs = computed(() => {
    const total = this.total();
    let offset = 0;

    return this.segments().map((item) => {
      const length = total > 0 ? (Math.max(item.value, 0) / total) * CIRCUMFERENCE : 0;
      const arc = {
        label: item.label,
        color: item.color,
        dashArray: `${length} ${CIRCUMFERENCE - length}`,
        dashOffset: -offset,
        visible: length > 0,
      };

      offset += length;
      return arc;
    });
  });

  protected readonly legend = computed(() => {
    const total = this.total();

    return this.segments().map((item) => ({
      label: item.label,
      color: item.color,
      count: this.numberFormat().format(item.value),
      percent: this.percentFormat().format(total > 0 ? item.value / total : 0),
    }));
  });
}
