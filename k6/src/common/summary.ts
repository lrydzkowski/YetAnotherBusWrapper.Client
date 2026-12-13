type SummaryMetric = {
  type: string;
  contains: string;
  values: Record<string, number>;
  thresholds?: Record<string, { ok: boolean }>;
};

export type SummaryData = {
  metrics: Record<string, SummaryMetric>;
};

export const createSummaryOutputs = (scenarioName: string, data: SummaryData): Record<string, string> => {
  const jsonPath = __ENV.K6_SUMMARY_JSON_PATH || `results/${scenarioName}-summary.json`;

  return {
    stdout: formatTextSummary(scenarioName, jsonPath, data),
    [jsonPath]: JSON.stringify(data, null, 2),
  };
};

const formatTextSummary = (scenarioName: string, jsonPath: string, data: SummaryData): string => {
  const metricLines = Object.keys(data.metrics)
    .sort()
    .flatMap((name) => formatMetric(name, data.metrics[name]));

  return [``, `Scenario: ${scenarioName}`, ...metricLines, ``, `JSON summary: ${jsonPath}`, ``].join('\n');
};

const formatMetric = (name: string, metric: SummaryMetric): string[] => {
  const values = Object.entries(metric.values)
    .sort(([left], [right]) => left.localeCompare(right))
    .map(([key, value]) => `${key}=${formatValue(metric, key, value)}`)
    .join(' ');
  const thresholdLines = Object.entries(metric.thresholds ?? {}).map(
    ([expression, result]) => `    ${result.ok ? 'PASS' : 'FAIL'} ${expression}`,
  );

  return [`  ${name}: ${values}`, ...thresholdLines];
};

const formatValue = (metric: SummaryMetric, key: string, value: number): string => {
  if (metric.contains === 'time' && key !== 'count' && key !== 'rate') {
    return `${value.toFixed(2)}ms`;
  }

  if (metric.type === 'rate' && key === 'rate') {
    return `${(value * 100).toFixed(2)}%`;
  }

  return Number.isInteger(value) ? `${value}` : value.toFixed(2);
};
