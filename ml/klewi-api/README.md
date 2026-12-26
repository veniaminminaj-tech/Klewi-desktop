# Klewi API

A small CPU inference HTTP service for the custom byte-level Klewi Transformer.

This crate is deliberately separate from `ml/klewi-rust`: the trainer continues to use `tch`, while the serving process uses Candle and does not require LibTorch.

## Model files

Create `ml/klewi-api/models/` and place both files there:

- `klewi-medium.safetensors`
- `config.json`

The config must be the JSON emitted by the existing Rust trainer. The loader expects the trainer's existing tensor names and shapes; it does not convert or rewrite the checkpoint.

You can override paths with `KLEWI_MODEL_PATH` and `KLEWI_CONFIG_PATH`.

## Run locally

From this directory:

```sh
KLEWI_API_KEY="replace-with-a-long-random-secret" cargo run --release
```

The service listens on `0.0.0.0:$PORT` (default 10000).

## Endpoints

- `GET /health` — public health check.
- `POST /chat` — requires the `x-api-key` header.

Example request:

```json
{
  "message": "Привіт",
  "history": [
    {"role": "user", "content": "Ти хто?"},
    {"role": "assistant", "content": "Я Klewi."}
  ]
}
```

Example response:

```json
{"reply":"..."}
```

The API keeps no conversation history on the server. The caller sends the relevant local history with each request.

## Render settings

Set the service Root Directory to `ml/klewi-api`.

- Build Command: `cargo build --release`
- Start Command: `./target/release/klewi-api`
- Environment: `KLEWI_API_KEY` (required, at least 24 characters)

The model files must be made available at runtime at the paths above. Do not put API secrets in browser JavaScript or commit them to Git.
