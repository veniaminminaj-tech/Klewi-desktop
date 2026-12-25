# Klewi Small and Medium

Byte-level causal Transformer language-model experiments trained from scratch on CPU.

## Model sizes

| Preset | Approx. parameters | Width | Layers | Attention heads | Context |
|---|---:|---:|---:|---:|---:|
| Small | 1.0M | 128 | 4 | 4 | 128 bytes |
| Medium | 6.45M | 256 | 8 | 8 | 256 bytes |

Both presets use a 256-ID UTF-8 byte vocabulary and PyTorch CPU training. These are research prototypes, not replacements for capable pretrained assistants.

## Training data

The default dataset combines `data/train.jsonl` and `data/anti_slop.md`. The Anti-Slop rules are training text, not a runtime system prompt. The small starter corpus is not enough to teach either model reliable instruction following. Add a large, diverse, licensed dataset and evaluate outputs before relying on the model. Do not add private conversations or personal data without permission.

## Train Small locally

```powershell
py -m pip install -r ml/klewi-small/requirements.txt
py ml/klewi-small/train.py --preset small --steps 500
py ml/klewi-small/generate.py --model-dir output --prompt "Привіт, Klewi:"
```

## Train Medium locally

```powershell
py ml/klewi-small/train.py --preset medium --steps 500 --batch-size 2
py ml/klewi-small/generate.py --model-dir output-medium --prompt "Привіт, Klewi:"
```

Medium uses about 6.45 million parameters and a 256-byte context. It requires more CPU time and memory than Small. Start with 200-500 steps to verify the pipeline; more steps do not compensate for weak or repetitive data.

You can override dimensions with `--width`, `--layers`, `--heads`, and `--seq-len`. Custom datasets can be supplied with `--data`; JSONL files need a `text` field and other files are read as text/Markdown.

## GitHub Actions

- **Train Klewi Small (CPU)** keeps the original Small workflow.
- **Train Klewi Medium (CPU)** trains the Medium preset and uploads `klewi-medium-model` as an artifact.

Open **Actions**, select the workflow, choose a step count, and run it. Download the artifact from the completed run. Artifacts are temporary and expire after 14 days; weights are not committed to the repository.

## Internet retrieval

`internet.py` provides keyless public-web search and a limited page collector. `generate.py --web` adds a short search extract to the prompt. This is experimental retrieval, not model knowledge or reliable source-grounded answering. Review sources yourself and only collect content you are allowed to use.

## Limitations

These models predict the next byte; they are not instruction-tuned assistants. Their quality depends on corpus size, diversity, training, and evaluation. A larger parameter count alone does not guarantee better answers.
