export const sendModes = ['single', 'batch'] as const;

export type SendMode = (typeof sendModes)[number];

export type SendMessagesRequest = {
  count: number;
  payloadSizeBytes: number;
  mode: SendMode;
};
