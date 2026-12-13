import exec from 'k6/execution';
import { Options, Scenario, Threshold } from 'k6/options';
import { ConstantArrivalRateConfig, RampingArrivalRateConfig, ScenarioConfig } from '../models/scenario-config.ts';
import { SenderApiTarget } from '../models/sender-api-target.ts';
import { sendQueueMessages, sendTopicMessages } from '../requests.ts';

const failedRequestsThreshold = 'rate<0.01';
const durationThreshold = 'p(95)<500';
const summaryTrendStats = ['avg', 'min', 'med', 'max', 'p(90)', 'p(95)', 'p(99)'];

export const buildConstantArrivalRateOptions = (scenarioName: string, config: ConstantArrivalRateConfig): Options =>
  buildOptions(
    scenarioName,
    {
      executor: 'constant-arrival-rate',
      rate: config.rate,
      timeUnit: config.timeUnit,
      duration: config.duration,
      preAllocatedVUs: config.preAllocatedVUs,
      maxVUs: config.maxVUs,
    },
    [failedRequestsThreshold],
  );

export const buildRampingArrivalRateOptions = (scenarioName: string, config: RampingArrivalRateConfig): Options =>
  buildOptions(
    scenarioName,
    {
      executor: 'ramping-arrival-rate',
      startRate: config.startRate,
      timeUnit: config.timeUnit,
      stages: config.stages,
      preAllocatedVUs: config.preAllocatedVUs,
      maxVUs: config.maxVUs,
    },
    [{ threshold: failedRequestsThreshold, abortOnFail: true, delayAbortEval: '30s' }],
  );

export const sendConfiguredMessages = (target: SenderApiTarget, config: ScenarioConfig): void => {
  if (isQueueIteration(exec.scenario.iterationInTest, config.queueRatio)) {
    sendQueueMessages(target, config.request);
    return;
  }

  sendTopicMessages(target, config.request);
};

const isQueueIteration = (iteration: number, queueRatio: number): boolean =>
  Math.floor((iteration + 1) * queueRatio) > Math.floor(iteration * queueRatio);

const buildOptions = (scenarioName: string, scenario: Scenario, failedRequestsThresholds: Threshold[]): Options => ({
  scenarios: { [scenarioName]: scenario },
  thresholds: {
    http_req_failed: failedRequestsThresholds,
    http_req_duration: [durationThreshold],
  },
  summaryTrendStats,
});
