use egui::*;
use egui_code_editor::{CodeEditor, Syntax};
use std::time::Instant;
fn main() {
    for n in [10000, 100000] {
        let mut text = std::env::var("TSDM_EDITOR_CORPUS")
            .map(|dir| std::fs::read_to_string(format!("{dir}/{n}.sql")).unwrap())
            .unwrap_or_else(|_| "SELECT 1;\n".repeat(n));
        let context = Context::default();
        let syntax = Syntax::sql();
        let mut editor = CodeEditor::default();
        let mut samples = Vec::new();
        for i in 0..51 {
            let _ = context.run_ui(RawInput::default(), |ui| {
                let start = Instant::now();
                if i > 0 {
                    text.insert(0, 'a')
                }
                editor.show(ui, &mut text, &syntax);
                if i > 0 {
                    samples.push(start.elapsed().as_secs_f64() * 1000.)
                }
            });
        }
        assert_eq!(samples.len(), 50);
        samples.sort_by(f64::total_cmp);
        println!("{n} lines, p95 {:.3} ms", samples[47]);
    }
}
