# Klewi Small

A tiny byte-level Transformer language-model experiment trained from scratch on CPU.

## What this is

- Small causal Transformer (about 1M parameters, not a Gemma replacement).
- UTF-8 byte tokenizer (256 token IDs; no tokenizer training step).
- PyTorch CPU training.
- Weights saved as `.safetensors`.
- GitHub Actions workflow uploads trained weights as a build artifact.

The included JSONL file is only a smoke-test dataset. It is far too small to produce a useful chatbot. Add a large, licensed, high-quality corpus before expecting meaningful language generation. Do not add private conversations or personal data without permission.

## Run locally on Windows

```powershell
py -m venv .venv
.venv\\Scripts\\Activate.ps1
py -m pip install -r ml/klewi-small/requirements.txt
py ml/klewi-small/internet.py search "Rust ownership"
py ml/klewi-small/internet.py collect "Rust programming basics" --max-pages 3
py ml/klewi-small/train.py --steps 500
py ml/klewi-small/generate.py --prompt "Привіт, Klewi:"
py ml/klewi-small/generate.py --prompt "Поясни ownership у Rust" --web
```

## Internet access (no API key)

`internet.py` adds two tools:

- `search "your question"` searches the public web using DuckDuckGo and prints page titles, links, and snippets.
- `collect "topic" --max-pages 3` fetches a few public HTTPS pages and appends their text to `ml/klewi-small/data/web.jsonl`.

`generate.py --web` performs a search for the prompt and adds a very short extract from the first result to the model's context. This is experimental: the model has only a 128-byte context window and about 1M parameters, so it will not reliably understand sources or produce grounded answers. Always open and verify the displayed source links yourself.

The collector checks public IP addresses, respects each site's `robots.txt`, accepts HTML only, limits page size, and avoids following redirects. Review collected pages and their sources before training. Only collect material you are allowed to use; do not collect private/personal data or copyrighted books/articles wholesale.

The web tools are retrieval utilities, not a magical change to model weights. Training on collected text changes weights only after you run the trainer:

```powershell
py ml/klewi-small/train.py --data ml/klewi-small/data/web.jsonl --steps 500
```

For a combined dataset, merge reviewed rows into `train.jsonl` or create a combined JSONL file first. More steps do not replace high-quality, diverse data.

## Train on GitHub Actions

Open **Actions → Train Klewi Small (CPU) → Run workflow**. Choose the number of steps. The run uses a GitHub-hosted CPU runner and uploads `klewi-small-model` as an artifact. Download it from the completed workflow run.

GitHub Actions is not a permanent training server. It has runtime and usage limits; artifacts expire according to repository settings. This workflow does not commit model weights into the source repository.

## Dataset format

One JSON object per line:

```json
{"text":"Your licensed training text here."}
```

## Important

This is a character/byte-level research prototype. It is not instruction-tuned, does not have reliable chat behavior, and will initially produce low-quality text. The tiny starter dataset exists only to test the training pipeline.

## Instruction-following starter examples

The starter JSONL also includes short Ukrainian/English dialogue examples that teach the model to:
- answer ordinary coding, Linux, and project questions directly;
- ask one concise clarification when essential details are missing;
- avoid generic refusals, lectures, and unnecessary disclaimers for benign tasks;
- be honest about uncertainty and never claim code was tested when it was not;
- keep a brief boundary for requests involving credential theft, covert abuse, or real-world harm, and redirect to defensive or authorized alternatives.

These examples do not make the model unrestricted or reliably instruction-following. This is still a tiny next-byte prediction model, not a chat-tuned assistant. Its behavior depends heavily on dataset size, quality, and evaluation. Add substantial, permissioned, diverse training data and run evaluations before treating it as useful.
