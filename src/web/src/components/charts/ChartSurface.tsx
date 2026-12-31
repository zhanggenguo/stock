import { useEffect, useRef } from 'react';
import * as echarts from 'echarts/core';
import { LineChart } from 'echarts/charts';
import { GridComponent, LegendComponent, TooltipComponent, AriaComponent, DataZoomInsideComponent } from 'echarts/components';
import { CanvasRenderer } from 'echarts/renderers';
import type { EChartsOption } from 'echarts';

echarts.use([LineChart, GridComponent, LegendComponent, TooltipComponent, AriaComponent, DataZoomInsideComponent, CanvasRenderer]);

export default function ChartSurface({ option, active, label }: { option: EChartsOption; active: boolean; label: string }) {
  const element = useRef<HTMLDivElement>(null);
  const chart = useRef<echarts.EChartsType | null>(null);
  useEffect(() => {
    const host = element.current;
    if (!host) return;
    const instance = echarts.init(host);
    chart.current = instance;
    const observer = new ResizeObserver(() => { if (host.clientWidth && host.clientHeight) instance.resize(); });
    observer.observe(host);
    return () => { observer.disconnect(); instance.dispose(); chart.current = null; };
  }, []);
  useEffect(() => {
    // ECharts limits inside zoom and panning to the category data range.
    const axis = option.xAxis;
    const series = Array.isArray(option.series) ? option.series : option.series ? [option.series] : [];
    let boundedAxis = axis;
    if (axis && !Array.isArray(axis) && axis.type === 'category' && 'data' in axis && Array.isArray(axis.data)
      && axis.min == null && axis.max == null) {
      let first = axis.data.length, last = -1;
      for (const item of series) {
        if (!('data' in item) || !Array.isArray(item.data)) continue;
        item.data.forEach((point, index) => {
          const value = point != null && typeof point === 'object' && 'value' in point ? point.value : point;
          if (typeof value === 'number' && Number.isFinite(value)) {
            first = Math.min(first, index);
            last = Math.max(last, index);
          }
        });
      }
      if (last >= first && last < axis.data.length) boundedAxis = { ...axis, min: first, max: last };
    }
    chart.current?.setOption({
      ...option,
      xAxis: boundedAxis,
      dataZoom: option.dataZoom ?? [{ type: 'inside', xAxisIndex: 0, start: 0, end: 100,
        filterMode: 'none', moveOnMouseMove: true, moveOnMouseWheel: false, zoomOnMouseWheel: 'ctrl' }],
    }, { notMerge: true });
  }, [option]);
  useEffect(() => {
    if (!active) return;
    const frame = requestAnimationFrame(() => chart.current?.resize());
    return () => cancelAnimationFrame(frame);
  }, [active]);
  return <div ref={element} className="chart-surface" role="img" aria-label={label} />;
}
