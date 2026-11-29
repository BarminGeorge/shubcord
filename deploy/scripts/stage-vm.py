#!/usr/bin/env python3
import argparse
import base64
import json
import os
import re
import subprocess
import tempfile
import time
from urllib.error import HTTPError, URLError
from urllib.request import Request, urlopen

IAM_URL = "https://iam.api.cloud.yandex.net/iam/v1/tokens"
COMPUTE_URL = "https://compute.api.cloud.yandex.net/compute/v1/instances"


def api(url, *, token=None, payload=None):
    headers = {"Accept": "application/json"}
    if token is not None:
        headers["Authorization"] = f"Bearer {token}"
    if payload is not None:
        headers["Content-Type"] = "application/json"
    data = json.dumps(payload).encode() if payload is not None else None
    try:
        with urlopen(Request(url, data=data, headers=headers), timeout=15) as response:
            return json.load(response)
    except HTTPError as error:
        raise RuntimeError(f"Yandex Cloud API returned HTTP {error.code} for {url}") from error
    except (URLError, TimeoutError) as error:
        raise RuntimeError(f"Could not reach Yandex Cloud API at {url}") from error


def base64url(data):
    return base64.urlsafe_b64encode(data).rstrip(b"=")


def iam_token(key):
    now = int(time.time())
    header = {"alg": "PS256", "typ": "JWT", "kid": key["id"]}
    claims = {"iss": key["service_account_id"], "aud": IAM_URL, "iat": now, "exp": now + 300}
    message = b".".join(base64url(json.dumps(part).encode()) for part in (header, claims))

    with tempfile.NamedTemporaryFile() as keyfile:
        pem = key["private_key"]
        keyfile.write(pem[pem.index("-----BEGIN "):].encode())
        keyfile.flush()
        signature = subprocess.run(
            ["openssl", "dgst", "-sha256", "-sign", keyfile.name,
             "-sigopt", "rsa_padding_mode:pss", "-sigopt", "rsa_pss_saltlen:digest"],
            input=message, capture_output=True, check=True,
        ).stdout

    jwt = b".".join((message, base64url(signature))).decode()
    return api(IAM_URL, payload={"jwt": jwt})["iamToken"]


def set_power(instance_id, token, command):
    target = {"start": "RUNNING", "stop": "STOPPED"}[command]
    source = {"start": "STOPPED", "stop": "RUNNING"}[command]
    instance_url = f"{COMPUTE_URL}/{instance_id}"
    deadline = time.monotonic() + 180

    while time.monotonic() < deadline:
        status = api(instance_url, token=token)["status"]
        if status == target:
            print(f"Stage VM is {target}.")
            return
        if status == source:
            break
        if status not in {"STARTING", "STOPPING", "RESTARTING"}:
            raise RuntimeError(f"Cannot {command} the stage VM in state {status}")
        time.sleep(5)
    else:
        raise RuntimeError(f"Timed out waiting to {command} the stage VM")

    api(f"{instance_url}:{command}", token=token, payload={})
    while time.monotonic() < deadline:
        status = api(instance_url, token=token)["status"]
        if status == target:
            print(f"Stage VM {command} completed.")
            return
        if status == source:
            raise RuntimeError(f"Stage VM {command} operation did not succeed")
        if status not in {"STARTING", "STOPPING", "RESTARTING"}:
            raise RuntimeError(f"Cannot {command} the stage VM in state {status}")
        time.sleep(5)
    raise RuntimeError(f"Timed out waiting to {command} the stage VM")


def main():
    parser = argparse.ArgumentParser(description="Start or stop the stage VM")
    parser.add_argument("command", choices=("start", "stop"))
    args = parser.parse_args()
    instance_id = os.environ.get("VM_ID", "")
    if not re.fullmatch(r"[a-z0-9]{1,50}", instance_id):
        parser.error("Set VM_ID to the stage virtual machine ID")
    try:
        key = json.loads(os.environ["YC_SA_KEY"])
        set_power(instance_id, iam_token(key), args.command)
    except (KeyError, ValueError, TypeError, subprocess.CalledProcessError):
        parser.exit(1, "Could not read or use a Yandex Cloud credential or API response. Check YC_SA_KEY.\n")
    except RuntimeError as error:
        parser.exit(1, f"{error}\n")


if __name__ == "__main__":
    main()
