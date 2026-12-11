import { ChangeDetectionStrategy, Component, computed, input, signal } from '@angular/core';

export interface BarChartSeries {
  label: string;
  color: string;
  striped?: boolean;
}

export interface BarChartGroup {
  label: string;
  tooltipLabel: string;
  values: number[];
}

interface BarShape {
  x: number;
  y: number;
  width: number;
  height: number;
  color: string;
  striped: boolean;
}

interface GroupShape {
  index: number;
  x: number;
  width: number;
  center: number;
  label: string | null;
  bars: BarShape[];
}

const WIDTH = 640;
const HEIGHT = 260;
const PADDING = { top: 12, right: 8, bottom: 28, left: 40 };
const MAX_X_LABELS = 8;
const TICK_COUNT = 4;

let nextId = 0;

@Component({
  selector: 'app-bar-chart',
  templateUrl: './bar-chart.component.html',
  styleUrl: './bar-chart.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class BarChartComponent {
  readonly groups = input.required<BarChartGroup[]>();
  readonly series = input.required<BarChartSeries[]>();
  readonly ariaLabel = input.required<string>();
  readonly locale = input('en-US');

  protected readonly width = WIDTH;
  protected readonly height = HEIGHT;
  protected readonly padding = PADDING;
  protected readonly plotBottom = HEIGHT - PADDING.bottom;
  protected readonly patternId = `bar-chart-stripes-${nextId++}`;

  protected readonly active = signal<number | null>(null);

  private readonly numberFormat = computed(() => new Intl.NumberFormat(this.locale()));

  protected readonly scale = computed(() => {
    const max = Math.max(0, ...this.groups().flatMap((group) => group.values));
    const step = niceStep(max / TICK_COUNT);
    const top = Math.max(step * TICK_COUNT, Math.ceil(max / step) * step);
    const ticks: number[] = [];

    for (let value = 0; value <= top; value += step) {
      ticks.push(value);
    }

    return { top, ticks };
  });

  protected readonly yTicks = computed(() => {
    const { ticks } = this.scale();
    return ticks.map((value) => ({ y: this.toY(value), label: this.numberFormat().format(value) }));
  });

  protected readonly shapes = computed<GroupShape[]>(() => {
    const groups = this.groups();
    const series = this.series();
    const plotWidth = WIDTH - PADDING.left - PADDING.right;
    const slot = groups.length > 0 ? plotWidth / groups.length : plotWidth;
    const gap = Math.min(slot * 0.25, 12);
    const barWidth = series.length > 0 ? Math.max((slot - gap) / series.length, 1) : 0;
    const labelStep = Math.max(1, Math.ceil(groups.length / MAX_X_LABELS));

    return groups.map((group, index) => {
      const x = PADDING.left + index * slot;
      const showLabel = (groups.length - 1 - index) % labelStep === 0;

      return {
        index,
        x,
        width: slot,
        center: x + slot / 2,
        label: showLabel ? group.label : null,
        bars: series.map((item, seriesIndex) => {
          const value = group.values[seriesIndex] ?? 0;
          const y = this.toY(value);

          return {
            x: x + gap / 2 + seriesIndex * barWidth,
            y,
            width: barWidth,
            height: this.plotBottom - y,
            color: item.color,
            striped: !!item.striped,
          };
        }),
      };
    });
  });

  protected readonly tooltip = computed(() => {
    const index = this.active();
    const group = index === null ? undefined : this.groups()[index];

    if (index === null || !group) {
      return null;
    }

    const shape = this.shapes()[index];

    return {
      title: group.tooltipLabel,
      left: (shape.center / WIDTH) * 100,
      rows: this.series().map((item, seriesIndex) => ({
        label: item.label,
        color: item.color,
        striped: !!item.striped,
        value: this.numberFormat().format(group.values[seriesIndex] ?? 0),
      })),
    };
  });

  protected show(index: number): void {
    this.active.set(index);
  }

  protected hide(index: number): void {
    if (this.active() === index) {
      this.active.set(null);
    }
  }

  private toY(value: number): number {
    const top = this.scale().top;
    const plotHeight = this.plotBottom - PADDING.top;
    return top > 0 ? this.plotBottom - (value / top) * plotHeight : this.plotBottom;
  }
}

function niceStep(raw: number): number {
  if (raw <= 1) {
    return 1;
  }

  const magnitude = Math.pow(10, Math.floor(Math.log10(raw)));
  const normalized = raw / magnitude;
  const factor = normalized <= 1 ? 1 : normalized <= 2 ? 2 : normalized <= 5 ? 5 : 10;

  return factor * magnitude;
}
