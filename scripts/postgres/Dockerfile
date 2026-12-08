FROM postgres:18.7-alpine3.25@sha256:28d7b78a525431923d3d0131e6c35b0daea76c6f05d764fecfadc72f6203e607 AS base

FROM base AS build
# curl-dev is only here because Postgres 18's libpq refers to it, and py3-yaml because
# pgBackRest generates part of its code while compiling.
RUN apk add --no-cache build-base pkgconf meson py3-yaml curl-dev \
    openssl-dev libxml2-dev lz4-dev zstd-dev bzip2-dev zlib-dev

# The commits of pgvector v0.8.7 and pgBackRest release/2.60.1.
ADD https://github.com/pgvector/pgvector.git#f37c13f68b57d2c3472b2214fbcff699d6d34876 /src/pgvector
ADD https://github.com/pgbackrest/pgbackrest.git#7aeba299c49abd768ca741506569007a5cab0870 /src/pgbackrest

# Without the empty OPTFLAGS pgvector is tuned for the machine that builds it and can crash on others.
RUN make -C /src/pgvector -j"$(nproc)" OPTFLAGS="" with_llvm=no \
 && make -C /src/pgvector install DESTDIR=/out with_llvm=no

# Compiled because Alpine's package would install a second Postgres next to the image's own.
RUN meson setup /build/pgbackrest /src/pgbackrest --buildtype=release \
 && ninja -C /build/pgbackrest \
 && install -Dm755 /build/pgbackrest/src/pgbackrest /out/usr/local/bin/pgbackrest \
 && strip /out/usr/local/bin/pgbackrest

FROM base
RUN apk add --no-cache libxml2 lz4-libs zstd-libs libbz2
COPY --from=build /out/ /
