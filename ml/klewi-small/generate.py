import argparse
import json
from pathlib import Path

import torch
from safetensors.torch import load_file
from model import KlewiSmall

def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--prompt", default="Привіт, я Klewi.")
    parser.add_argument("--model-dir", default="output")
    parser.add_argument("--new-bytes", type=int, default=160)
    args = parser.parse_args()

    cfg = json.loads((Path(args.model_dir) / "config.json").read_text(encoding="utf-8"))
    model = KlewiSmall(
        vocab_size=cfg["vocab_size"], width=cfg["width"], layers=cfg["layers"],
        heads=cfg["heads"], max_seq=cfg["max_seq"]
    )
    model.load_state_dict(load_file(str(Path(args.model_dir) / "klewi-small.safetensors")))
    model.eval()
    ids = torch.tensor([list(args.prompt.encode("utf-8"))], dtype=torch.long)
    with torch.no_grad():
        for _ in range(args.new_bytes):
            context = ids[:, -cfg["max_seq"]:]
            logits = model(context)[:, -1, :]
            next_id = torch.multinomial(torch.softmax(logits / 0.9, dim=-1), 1)
            ids = torch.cat([ids, next_id], dim=1)
    print(ids[0].tolist())
    try:
        print(bytes(ids[0].tolist()).decode("utf-8", errors="replace"))
    except Exception:
        pass

if __name__ == "__main__":
    main()
