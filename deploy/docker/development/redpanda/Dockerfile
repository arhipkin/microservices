# Keep the upstream Redpanda runtime and its non-root user.
FROM docker.io/redpandadata/redpanda:v26.3.2

# rpk redpanda start writes a temporary redpanda.yaml next to the active
# config and preserves the config file ownership. Make this directory and
# its config files writable/owned by the same non-root user that runs rpk.
USER root
RUN chown redpanda:redpanda /etc/redpanda

COPY --chown=redpanda:redpanda redpanda.yaml /etc/redpanda/redpanda.yaml
COPY --chown=redpanda:redpanda .bootstrap.yaml /etc/redpanda/.bootstrap.yaml

USER redpanda
