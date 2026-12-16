FROM dxflrs/garage:v2.2.0@sha256:45a61ce3f7c9c24fc23d9ed2b09b27ed560ab87b34605d175d5c588f539c24e4 AS garage-bin
FROM alpine:3.24@sha256:f59abe656b692d901e184be3445e084786602108599d2a51d229c0f5a48c71bf AS final
# init.sh validates Garage's JSON layout and credential receipts with python3.
RUN apk add --no-cache python3
COPY --from=garage-bin /garage /garage
COPY scripts/garage-init/init.sh /scripts/init.sh
RUN chmod +x /scripts/init.sh
ENTRYPOINT ["/bin/sh", "/scripts/init.sh"]
