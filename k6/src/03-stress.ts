import { Options } from 'k6/options';
import { buildRampingArrivalRateOptions, sendConfiguredMessages } from './common/scenario.ts';
import { createSummaryOutputs, SummaryData } from './common/summary.ts';
import { loadRampingArrivalRateConfig, loadSenderApiTarget } from './models/test-data.ts';

const scenarioName = '03-stress';
const config = loadRampingArrivalRateConfig(scenarioName);
const target = loadSenderApiTarget();

export const options: Options = buildRampingArrivalRateOptions(scenarioName, config);

export default function (): void {
  sendConfiguredMessages(target, config);
}

export function handleSummary(data: SummaryData): Record<string, string> {
  return createSummaryOutputs(scenarioName, data);
}
