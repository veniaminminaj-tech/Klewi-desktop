use anyhow::{bail, Context, Result};
use clap::{Parser, ValueEnum};
use rand::Rng;
use serde::Serialize;
use std::{fs, path::{Path, PathBuf}};
use tch::{nn, nn::OptimizerConfig, no_grad, Device, Kind, Tensor};

#[derive(Clone, Copy, Debug, ValueEnum)]
enum Preset { Small, Medium }

#[derive(Parser)]
#[command(name = "klewi-train", about = "Native Rust trainer for the Klewi byte-level Transformer")]
struct Args {
    #[arg(long, value_enum, default_value = "small")]
    preset: Preset,
    #[arg(long, default_value_t = 500)]
    steps: usize,
    #[arg(long, default_value_t = 0)]
    batch_size: usize,
    #[arg(long, default_value_t = 3e-4)]
    lr: f64,
    #[arg(long, default_value_t = 42)]
    seed: u64,
    #[arg(long, default_value = "output")]
    output: PathBuf,
    #[arg(long, required = true, num_args = 1..)]
    data: Vec<PathBuf>,
}

#[derive(Serialize)]
struct Config {
    model_type: String,
    model_file: String,
    vocab_size: usize,
    width: i64,
    layers: usize,
    heads: i64,
    max_seq: i64,
    parameters: usize,
    training_steps: usize,
    tokenizer: &'static str,
    training_data: Vec<String>,
    trainer: &'static str,
}

struct Block {
    qkv_w: Tensor, qkv_b: Tensor,
    attn_w: Tensor, attn_b: Tensor,
    ff1_w: Tensor, ff1_b: Tensor,
    ff2_w: Tensor, ff2_b: Tensor,
    norm1_w: Tensor, norm1_b: Tensor,
    norm2_w: Tensor, norm2_b: Tensor,
}

struct Model {
    token_w: Tensor,
    position_w: Tensor,
    blocks: Vec<Block>,
    norm_w: Tensor,
    norm_b: Tensor,
    output_w: Tensor,
    width: i64,
    heads: i64,
}

fn weight(p: &nn::Path, name: &str, out: i64, input: i64) -> Tensor {
    p.var(name, &[out, input], nn::init::DEFAULT_KAIMING_UNIFORM)
}
fn bias(p: &nn::Path, name: &str, size: i64) -> Tensor {
    p.var(name, &[size], nn::Init::Const(0.0))
}
fn norm_params(p: &nn::Path, prefix: &str, size: i64) -> (Tensor, Tensor) {
    (p.sub(prefix).var("weight", &[size], nn::Init::Const(1.0)),
     p.sub(prefix).var("bias", &[size], nn::Init::Const(0.0)))
}

impl Model {
    fn new(vs: &nn::Path, width: i64, layers: usize, heads: i64, max_seq: i64) -> Self {
        let token_w = vs.sub("token").var("weight", &[256, width], nn::Init::Randn { mean: 0.0, stdev: 1.0 });
        let position_w = vs.sub("position").var("weight", &[max_seq, width], nn::Init::Randn { mean: 0.0, stdev: 1.0 });
        let mut blocks = Vec::with_capacity(layers);
        for i in 0..layers {
            let p = vs.sub("blocks").sub("layers").sub(i.to_string());
            let (norm1_w, norm1_b) = norm_params(&p, "norm1", width);
            let (norm2_w, norm2_b) = norm_params(&p, "norm2", width);
            blocks.push(Block {
                qkv_w: weight(&p.sub("self_attn"), "in_proj_weight", width * 3, width),
                qkv_b: bias(&p.sub("self_attn"), "in_proj_bias", width * 3),
                attn_w: weight(&p.sub("self_attn").sub("out_proj"), "weight", width, width),
                attn_b: bias(&p.sub("self_attn").sub("out_proj"), "bias", width),
                ff1_w: weight(&p.sub("linear1"), "weight", width * 4, width),
                ff1_b: bias(&p.sub("linear1"), "bias", width * 4),
                ff2_w: weight(&p.sub("linear2"), "weight", width, width * 4),
                ff2_b: bias(&p.sub("linear2"), "bias", width),
                norm1_w, norm1_b, norm2_w, norm2_b,
            });
        }
        let (norm_w, norm_b) = norm_params(vs, "norm", width);
        // PyTorch's original model ties output.weight to token.weight. Keep a named
        // checkpoint entry for strict compatibility with generate.py.
        let output_w = vs.sub("output").var_copy("weight", &token_w);
        Self { token_w, position_w, blocks, norm_w, norm_b, output_w, width, heads }
    }

    fn forward(&self, ids: &Tensor, train: bool) -> Tensor {
        let shape = ids.size();
        let (batch, seq) = (shape[0], shape[1]);
        let device = ids.device();
        let positions = Tensor::arange(seq, (Kind::Int64, device)).unsqueeze(0).expand([batch, seq], true);
        let mut x = self.token_w.index_select(0, &ids.view([-1])).view([batch, seq, self.width])
            * (self.width as f64).sqrt()
            + self.position_w.index_select(0, &positions.view([-1])).view([batch, seq, self.width]);
        let head_dim = self.width / self.heads;
        let causal = Tensor::ones([seq, seq], (Kind::Bool, device)).triu(1);
        for b in &self.blocks {
            let residual = x.shallow_clone();
            let h = x.layer_norm([self.width], Some(&b.norm1_w), Some(&b.norm1_b), 1e-5, true);
            let qkv = h.linear(&b.qkv_w, Some(&b.qkv_b))
                .view([batch, seq, 3, self.heads, head_dim]).permute([2, 0, 3, 1, 4]);
            let q = qkv.get(0);
            let k = qkv.get(1);
            let v = qkv.get(2);
            let scores = (q.matmul(&k.transpose(-2, -1)) / (head_dim as f64).sqrt())
                .masked_fill(&causal, f64::NEG_INFINITY)
                .softmax(-1, Kind::Float)
                .dropout(0.1, train);
            let attended = scores.matmul(&v).transpose(1, 2).contiguous()
                .view([batch, seq, self.width])
                .linear(&b.attn_w, Some(&b.attn_b)).dropout(0.1, train);
            x = residual + attended;
            let residual = x.shallow_clone();
            let h = x.layer_norm([self.width], Some(&b.norm2_w), Some(&b.norm2_b), 1e-5, true);
            let ff = h.linear(&b.ff1_w, Some(&b.ff1_b)).gelu("none")
                .linear(&b.ff2_w, Some(&b.ff2_b)).dropout(0.1, train);
            x = residual + ff;
        }
        x.layer_norm([self.width], Some(&self.norm_w), Some(&self.norm_b), 1e-5, true)
            .matmul(&self.token_w.transpose(0, 1))
    }
}

fn load_dataset(paths: &[PathBuf]) -> Result<Vec<i64>> {
    let mut text = String::new();
    for path in paths {
        let contents = fs::read_to_string(path).with_context(|| format!("reading {}", path.display()))?;
        if path.extension().and_then(|s| s.to_str()) == Some("jsonl") {
            for (line_no, line) in contents.lines().enumerate() {
                if line.trim().is_empty() { continue; }
                let row: serde_json::Value = serde_json::from_str(line)
                    .with_context(|| format!("invalid JSON at {}:{}", path.display(), line_no + 1))?;
                if let Some(value) = row.get("text").and_then(|v| v.as_str()) {
                    text.push_str(value);
                    text.push_str("\n\n");
                }
            }
        } else {
            text.push_str(&contents);
            text.push_str("\n\n");
        }
    }
    if text.is_empty() { bail!("training dataset is empty"); }
    Ok(text.into_bytes().into_iter().map(i64::from).collect())
}

fn main() -> Result<()> {
    let args = Args::parse();
    if args.steps == 0 || args.lr <= 0.0 { bail!("steps and learning rate must be positive"); }
    tch::manual_seed(args.seed as i64);
    let (width, layers, heads, seq_len) = match args.preset {
        Preset::Small => (128, 4, 4, 128),
        Preset::Medium => (256, 8, 8, 256),
    };
    let batch_size = if args.batch_size == 0 {
        if matches!(args.preset, Preset::Medium) { 2 } else { 8 }
    } else { args.batch_size };
    let data = load_dataset(&args.data)?;
    if data.len() < seq_len as usize + 2 { bail!("dataset too short for context length {seq_len}"); }
    let device = Device::Cpu;
    let vs = nn::VarStore::new(device);
    let model = Model::new(&vs.root(), width, layers, heads, seq_len);
    let parameter_count: usize = vs.trainable_variables().iter().map(|t| t.numel()).sum();
    let mut optimizer = nn::AdamW { wd: 0.01, ..Default::default() }.build(&vs, args.lr)?;
    println!("Native Rust training | {:?} | {parameter_count} parameters | context={seq_len}", args.preset);
    let mut rng = rand::thread_rng();
    for step in 1..=args.steps {
        let mut xs = Vec::with_capacity(batch_size * seq_len as usize);
        let mut ys = Vec::with_capacity(batch_size * seq_len as usize);
        for _ in 0..batch_size {
            let start = rng.gen_range(0..(data.len() - seq_len as usize - 1));
            xs.extend_from_slice(&data[start..start + seq_len as usize]);
            ys.extend_from_slice(&data[start + 1..start + seq_len as usize + 1]);
        }
        let x = Tensor::from_slice(&xs).view([batch_size as i64, seq_len]);
        let y = Tensor::from_slice(&ys).view([-1]);
        let logits = model.forward(&x, true);
        let loss = logits.view([-1, 256]).cross_entropy_for_logits(&y);
        optimizer.zero_grad();
        loss.backward();
        optimizer.clip_grad_norm(1.0);
        optimizer.step();
        no_grad(|| {
            let mut output = model.output_w.shallow_clone();
            output.copy_(&model.token_w);
        });
        if step == 1 || step % 50 == 0 {
            println!("step {step}/{} | loss={:.4}", args.steps, loss.double_value(&[]));
        }
    }
    fs::create_dir_all(&args.output)?;
    let model_file = format!("klewi-{}.safetensors", match args.preset { Preset::Small => "small", Preset::Medium => "medium" });
    vs.save(args.output.join(&model_file))?;
    let config = Config {
        model_type: format!("klewi-{}-byte-gpt", match args.preset { Preset::Small => "small", Preset::Medium => "medium" }),
        model_file, vocab_size: 256, width, layers, heads, max_seq: seq_len,
        parameters: parameter_count, training_steps: args.steps, tokenizer: "UTF-8 bytes",
        training_data: args.data.iter().map(|p| p.display().to_string()).collect(),
        trainer: "Rust + tch",
    };
    fs::write(args.output.join("config.json"), serde_json::to_vec_pretty(&config)?)?;
    println!("Saved Rust-trained model to {}", args.output.display());
    Ok(())
}
