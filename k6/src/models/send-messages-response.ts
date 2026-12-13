export type SendStatus = 'Sent' | 'Skipped' | 'Failed';

export type SendMessagesResponse = {
  status: SendStatus;
  messageIds: string[];
};
