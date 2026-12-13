import { SendMessagesRequest } from './send-messages-request.ts';

export type ScenarioConfig = {
  timeUnit: string;
  preAllocatedVUs: number;
  maxVUs: number;
  queueRatio: number;
  request: SendMessagesRequest;
};

export type ConstantArrivalRateConfig = ScenarioConfig & {
  rate: number;
  duration: string;
};

export type RampingArrivalRateStage = {
  target: number;
  duration: string;
};

export type RampingArrivalRateConfig = ScenarioConfig & {
  startRate: number;
  stages: RampingArrivalRateStage[];
};
