# YetAnotherBusWrapper Client

Test applications, infrastructure, and load tests used to measure how the
YetAnotherBusWrapper library behaves under load in Azure. Terms defined in
the library's own glossary (Entity, Sender, Consumer, Provisioning, Message
type) keep their library meaning here.

## Language

### Applications

**Sender API**:
The application that accepts HTTP requests and sends messages to the queue
or the topic through the library.
_Avoid_: publisher API, producer API

**Queue Consumer API**:
The application whose consumer handles messages from the queue.
_Avoid_: queue receiver API, queue listener

**Topic Consumer API**:
The application whose consumer handles messages from the topic's
subscription.
_Avoid_: topic receiver API, subscriber API

### Load testing

**Send mode**:
Whether one request sends its messages one at a time or as a single
collection.
_Avoid_: batching flag, send strategy

**End-to-end latency**:
The time from when the Sender API creates a message to when a consumer
starts handling it.
_Avoid_: delivery time, lag

**Soak test**:
A load test that holds a steady request rate for hours to reveal memory or
resource growth over time.
_Avoid_: endurance test, long run
