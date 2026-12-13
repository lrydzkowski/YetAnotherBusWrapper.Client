import {
  ConstantArrivalRateConfig,
  RampingArrivalRateConfig,
  RampingArrivalRateStage,
  ScenarioConfig,
} from './scenario-config.ts';
import { SendMessagesRequest, SendMode, sendModes } from './send-messages-request.ts';
import { SenderApiTarget } from './sender-api-target.ts';

export const loadSenderApiTarget = (): SenderApiTarget => {
  const apiKey = requireEnvironmentVariable('SENDER_API_KEY');
  const baseUrl = __ENV.SENDER_API_BASE_URL || `https://${requireEnvironmentVariable('SENDER_API_HOST_NAME')}`;

  return { baseUrl: baseUrl.replace(/\/+$/, ''), apiKey };
};

export const loadConstantArrivalRateConfig = (scenarioName: string): ConstantArrivalRateConfig => {
  const config = readScenarioConfig(scenarioName) as ConstantArrivalRateConfig;
  const errors = collectScenarioConfigErrors(config);
  requirePositiveNumber(errors, 'rate', config.rate);
  requireNonEmptyString(errors, 'duration', config.duration);
  throwIfInvalid(scenarioName, errors);

  return config;
};

export const loadRampingArrivalRateConfig = (scenarioName: string): RampingArrivalRateConfig => {
  const config = readScenarioConfig(scenarioName) as RampingArrivalRateConfig;
  const errors = collectScenarioConfigErrors(config);
  requireIntegerInRange(errors, 'startRate', config.startRate, 0, Number.MAX_SAFE_INTEGER);
  validateStages(errors, config.stages);
  throwIfInvalid(scenarioName, errors);

  return config;
};

const readScenarioConfig = (scenarioName: string): unknown => {
  const path = import.meta.resolve(`../../config/${scenarioName}.json`);

  return JSON.parse(open(path));
};

const requireEnvironmentVariable = (name: string): string => {
  const value = __ENV[name];
  if (!value) {
    throw new Error(
      `Environment variable ${name} is required. Run the scenario through deploy/run-k6-local.ps1, or run k6 from the k6 folder and pass it with -e ${name}=...`,
    );
  }

  return value;
};

const collectScenarioConfigErrors = (config: ScenarioConfig): string[] => {
  const errors: string[] = [];
  requireNonEmptyString(errors, 'timeUnit', config.timeUnit);
  requireIntegerInRange(errors, 'preAllocatedVUs', config.preAllocatedVUs, 1, Number.MAX_SAFE_INTEGER);
  requireIntegerInRange(errors, 'maxVUs', config.maxVUs, config.preAllocatedVUs, Number.MAX_SAFE_INTEGER);
  requireNumberInRange(errors, 'queueRatio', config.queueRatio, 0, 1);
  validateRequest(errors, config.request);

  return errors;
};

const validateRequest = (errors: string[], request: SendMessagesRequest): void => {
  if (typeof request !== 'object' || request === null) {
    errors.push(`request must be an object but was ${JSON.stringify(request)}`);
    return;
  }

  requireIntegerInRange(errors, 'request.count', request.count, 1, 100);
  requireIntegerInRange(errors, 'request.payloadSizeBytes', request.payloadSizeBytes, 0, 200_000);
  if (!sendModes.includes(request.mode as SendMode)) {
    errors.push(`request.mode must be one of ${sendModes.join(', ')} but was ${JSON.stringify(request.mode)}`);
  }
};

const validateStages = (errors: string[], stages: RampingArrivalRateStage[]): void => {
  if (!Array.isArray(stages) || stages.length === 0) {
    errors.push(`stages must be a non-empty array but was ${JSON.stringify(stages)}`);
    return;
  }

  stages.forEach((stage, index) => {
    requireIntegerInRange(errors, `stages[${index}].target`, stage?.target, 0, Number.MAX_SAFE_INTEGER);
    requireNonEmptyString(errors, `stages[${index}].duration`, stage?.duration);
  });
};

const throwIfInvalid = (scenarioName: string, errors: string[]): void => {
  if (errors.length > 0) {
    throw new Error(`Invalid configuration in config/${scenarioName}.json: ${errors.join('; ')}`);
  }
};

const requirePositiveNumber = (errors: string[], name: string, value: unknown): void => {
  if (typeof value !== 'number' || !Number.isFinite(value) || value <= 0) {
    errors.push(`${name} must be a positive number but was ${JSON.stringify(value)}`);
  }
};

const requireNumberInRange = (errors: string[], name: string, value: unknown, min: number, max: number): void => {
  if (typeof value !== 'number' || !Number.isFinite(value) || value < min || value > max) {
    errors.push(`${name} must be a number from ${min} to ${max} but was ${JSON.stringify(value)}`);
  }
};

const requireIntegerInRange = (errors: string[], name: string, value: unknown, min: number, max: number): void => {
  if (typeof value !== 'number' || !Number.isInteger(value) || value < min || value > max) {
    errors.push(`${name} must be an integer from ${min} to ${max} but was ${JSON.stringify(value)}`);
  }
};

const requireNonEmptyString = (errors: string[], name: string, value: unknown): void => {
  if (typeof value !== 'string' || value.trim() === '') {
    errors.push(`${name} must be a non-empty string but was ${JSON.stringify(value)}`);
  }
};
