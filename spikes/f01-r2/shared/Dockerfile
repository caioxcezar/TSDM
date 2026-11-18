FROM ubuntu:24.04
ENV DEBIAN_FRONTEND=noninteractive
RUN apt-get update && apt-get install -y ca-certificates curl build-essential unixodbc-dev krb5-user python3 pkg-config && curl -fsSL https://packages.microsoft.com/config/ubuntu/24.04/packages-microsoft-prod.deb -o /tmp/ms.deb && dpkg -i /tmp/ms.deb && apt-get update && ACCEPT_EULA=Y apt-get install -y msodbcsql18 dotnet-sdk-10.0
RUN curl -fsSL https://sh.rustup.rs -o /tmp/rustup && sh /tmp/rustup -y --profile minimal
ENV PATH=/root/.cargo/bin:$PATH
WORKDIR /work
