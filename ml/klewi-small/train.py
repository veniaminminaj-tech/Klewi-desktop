import argparse
import json
import random
from pathlib import Path

import torch
import torch.nn.functional as F
from safetensors.torch import save_file

from model import KlewiSmall


def load_text(paths):
    texts = []
    for name in paths:
        path = Path(name)
        if not path.is_file():
            raise FileNotFoundError(f"Dataset file not found: {path}")
        if path.suffix.lower() == ".jsonl":
            for line_number, line in enumerate(path.read_text(encoding="utf-8").splitlines(), 1):
                if not line.strip():
                    continue
                try:
                    item = json.loads(line)
                except json.JSONDecodeError as exc:
                    raise ValueError(f"Invalid JSON in {path}:{line_number}: {exc}") from exc
                text = item.get("text", "")
                if text:
                    texts.append(text)
        else:
            text = path.read_text(encoding="utf-8").strip()
            if text:
                texts.append(text)
    if not texts:
        raise ValueError("Dataset is empty. Add JSONL rows with a 'text' field or a text/Markdown file.")
    return "\n\n".join(texts)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument(
        "--data",
        nargs="+",
        default=["ml/klewi-small/data/train.jsonl", "ml/klewi-small/data/anti_slop.md"],
        help="One or more datasets: JSONL files with a 'text' field or plain text/Markdown files.",
    )
    parser.add_argument("--steps", type=int, default=500)
    parser.add_argument("--batch-size", type=int, default=8)
    parser.add_argument("--seq-len", type=int, default=128)
    parser.add_argument("--lr", type=float, default=3e-4)
    parser.add_argument("--seed", type=int, default=42)
    parser.add_argument("--output", default="output")
    args = parser.parse_args()

    random.seed(args.seed)
    torch.manual_seed(args.seed)
    device = torch.device("cpu")
    text = load_text(args.data)
    encoded = torch.tensor(list(text.encode("utf-8")), dtype=torch.long)
    if len(encoded) < args.seq_len + 2:
        raise ValueError("Dataset is too short; add more text.")
    model = KlewiSmall(max_seq=args.seq_len).to(device)
    optimizer = torch.optim.AdamW(model.parameters(), lr=args.lr, weight_decay=0.01)
    model.train()

    for step in range(1, args.steps + 1):
        starts = torch.randint(0, len(encoded) - args.seq_len - 1, (args.batch_size,))
        x = torch.stack([encoded[i:i + args.seq_len] for i in starts])
        y = torch.stack([encoded[i + 1:i + args.seq_len + 1] for i in starts])
        logits = model(x)
        loss = F.cross_entropy(logits.reshape(-1, 256), y.reshape(-1))
        optimizer.zero_grad(set_to_none=True)
        loss.backward()
        torch.nn.utils.clip_grad_norm_(model.parameters(), 1.0)
        optimizer.step()
        if step == 1 or step % 50 == 0:
            print(f"step {step}/{args.steps} | loss={loss.item():.4f}", flush=True)

    out = Path(args.output)
    out.mkdir(parents=True, exist_ok=True)
    save_file(
        {k: v.detach().cpu().contiguous().clone() for k, v in model.state_dict().items()},
        str(out / "klewi-small.safetensors"),
    )
    (out / "config.json").write_text(json.dumps({
        "model_type": "klewi-small-byte-gpt",
        "vocab_size": 256,
        "width": 128,
        "layers": 4,
        "heads": 4,
        "max_seq": args.seq_len,
        "training_steps": args.steps,
        "tokenizer": "UTF-8 bytes",
        "training_data": args.data,
    }, indent=2), encoding="utf-8")
    print(f"Saved model to {out.resolve()}")


if __name__ == "__main__":
    main()
