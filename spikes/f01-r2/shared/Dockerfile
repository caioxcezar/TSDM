FROM ubuntu:24.04@sha256:73b999393d07f2bf65a40373778a44dc9a6d54ad7718d29247d8ff9413c4d6a8
ENV DEBIAN_FRONTEND=noninteractive
RUN apt-get update && apt-get install -y ca-certificates curl build-essential unixodbc-dev krb5-user python3 pkg-config && curl -fsSL https://packages.microsoft.com/config/ubuntu/24.04/packages-microsoft-prod.deb -o /tmp/ms.deb && dpkg -i /tmp/ms.deb && apt-get update && ACCEPT_EULA=Y apt-get install -y msodbcsql18=18.7.1.1-1 dotnet-sdk-10.0=10.0.115-0ubuntu1~24.04.1
RUN curl -fsSL https://sh.rustup.rs -o /tmp/rustup && sh /tmp/rustup -y --profile minimal --default-toolchain 1.100.0
ENV PATH=/root/.cargo/bin:$PATH
WORKDIR /work
