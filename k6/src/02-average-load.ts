import { Options } from 'k6/options';
import { buildConstantArrivalRateOptions, sendConfiguredMessages } from './common/scenario.ts';
import { createSummaryOutputs, SummaryData } from './common/summary.ts';
import { loadConstantArrivalRateConfig, loadSenderApiTarget } from './models/test-data.ts';

const scenarioName = '02-average-load';
const config = loadConstantArrivalRateConfig(scenarioName);
const target = loadSenderApiTarget();

export const options: Options = buildConstantArrivalRateOptions(scenarioName, config);

export default function (): void {
  sendConfiguredMessages(target, config);
}

export function handleSummary(data: SummaryData): Record<string, string> {
  return createSummaryOutputs(scenarioName, data);
}
