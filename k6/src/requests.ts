import { check } from 'k6';
import http, { RefinedResponse, ResponseType } from 'k6/http';
import { Trend } from 'k6/metrics';
import { SendMessagesRequest } from './models/send-messages-request.ts';
import { SendMessagesResponse } from './models/send-messages-response.ts';
import { SenderApiTarget } from './models/sender-api-target.ts';

const apiKeyHeaderName = 'X-Api-Key';

const requestTrends = {
  sendQueueMessages: new Trend('send_queue_messages_duration', true),
  sendTopicMessages: new Trend('send_topic_messages_duration', true),
};

export const sendQueueMessages = (target: SenderApiTarget, request: SendMessagesRequest): void => {
  const response = postSendMessages(target, '/messages/queue', 'sendQueueMessages', request);
  checkSendMessagesResponse('sendQueueMessages', response, request);
  requestTrends.sendQueueMessages.add(response.timings.duration);
};

export const sendTopicMessages = (target: SenderApiTarget, request: SendMessagesRequest): void => {
  const response = postSendMessages(target, '/messages/topic', 'sendTopicMessages', request);
  checkSendMessagesResponse('sendTopicMessages', response, request);
  requestTrends.sendTopicMessages.add(response.timings.duration);
};

const postSendMessages = (
  target: SenderApiTarget,
  path: string,
  endpointName: string,
  request: SendMessagesRequest,
): RefinedResponse<ResponseType | undefined> => {
  const params = {
    headers: {
      'Content-Type': 'application/json',
      [apiKeyHeaderName]: target.apiKey,
    },
    tags: {
      endpoint: endpointName,
      mode: request.mode,
    },
  };

  return http.post(`${target.baseUrl}${path}`, JSON.stringify(request), params);
};

const checkSendMessagesResponse = (
  endpointName: string,
  response: RefinedResponse<ResponseType | undefined>,
  request: SendMessagesRequest,
): void => {
  check(response, {
    [`${endpointName} response has status 202`]: (r) => r.status === 202,
    [`${endpointName} response reports all messages sent`]: (r) => {
      const body = parseSendMessagesResponse(r);

      return body?.status === 'Sent' && Array.isArray(body.messageIds) && body.messageIds.length === request.count;
    },
  });
};

const parseSendMessagesResponse = (
  response: RefinedResponse<ResponseType | undefined>,
): SendMessagesResponse | null => {
  if (response.status !== 202) {
    return null;
  }

  const body = response.json();
  if (typeof body !== 'object' || body === null || Array.isArray(body)) {
    return null;
  }

  return body as SendMessagesResponse;
};
