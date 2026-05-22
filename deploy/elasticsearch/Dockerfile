FROM docker.elastic.co/elasticsearch/elasticsearch:8.15.3

ARG ELASTICSEARCH_CLI_JAVA_OPTS=

RUN set -eux; \
    export CLI_JAVA_OPTS="${ELASTICSEARCH_CLI_JAVA_OPTS}"; \
    install_plugin_with_retry() { \
        plugin="$1"; \
        attempt=1; \
        while [ "$attempt" -le 5 ]; do \
            if elasticsearch-plugin list | grep -Fx "$plugin" > /dev/null; then \
                echo "Elasticsearch plugin already installed: $plugin"; \
                return 0; \
            fi; \
            if elasticsearch-plugin install --batch "$plugin"; then \
                return 0; \
            fi; \
            if [ "$attempt" -eq 5 ]; then \
                echo "Failed to install Elasticsearch plugin after $attempt attempts: $plugin"; \
                return 1; \
            fi; \
            sleep_seconds=$((attempt * 10)); \
            echo "Retrying Elasticsearch plugin install in ${sleep_seconds}s: $plugin"; \
            sleep "$sleep_seconds"; \
            attempt=$((attempt + 1)); \
        done; \
    }; \
    install_plugin_with_retry analysis-smartcn; \
    install_plugin_with_retry analysis-kuromoji; \
    install_plugin_with_retry analysis-icu
