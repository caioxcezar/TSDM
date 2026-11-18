use eframe::egui::{text::LayoutJob, *};
use std::sync::Arc;
pub fn layout(ui: &Ui, mut sql: &str, width: f32) -> Arc<Galley> {
    let mut job = LayoutJob::default();
    while !sql.is_empty() {
        let first = sql.chars().next().unwrap();
        let (end, color) = if sql.starts_with("--") {
            (
                sql.find('\n').unwrap_or(sql.len()),
                Color32::from_rgb(90, 153, 105),
            )
        } else if sql.starts_with("/*") {
            (
                sql.find("*/").map(|n| n + 2).unwrap_or(sql.len()),
                Color32::from_rgb(90, 153, 105),
            )
        } else if first == '\'' {
            (
                sql[1..].find('\'').map(|n| n + 2).unwrap_or(sql.len()),
                Color32::from_rgb(194, 117, 72),
            )
        } else if first.is_alphanumeric() || first == '_' {
            let end = sql
                .find(|c: char| !c.is_alphanumeric() && c != '_')
                .unwrap_or(sql.len());
            let color = if first.is_numeric() {
                Color32::from_rgb(158, 112, 177)
            } else if [
                "SELECT", "FROM", "WHERE", "TOP", "AS", "ORDER", "BY", "INSERT", "UPDATE", "NULL",
                "USE", "JOIN",
            ]
            .contains(&sql[..end].to_ascii_uppercase().as_str())
            {
                Color32::from_rgb(66, 143, 210)
            } else {
                ui.visuals().text_color()
            };
            (end, color)
        } else {
            (first.len_utf8(), ui.visuals().text_color())
        };
        job.append(
            &sql[..end],
            0.,
            TextFormat {
                font_id: FontId::monospace(14.),
                color,
                ..Default::default()
            },
        );
        sql = &sql[end..];
    }
    job.wrap.max_width = width;
    ui.fonts(|f| f.layout_job(job))
}
#[test]
fn typing_cost() {
    use std::time::Instant;
    for n in [10000, 100000] {
        let ctx = Context::default();
        let mut sql = "SELECT 1;\n".repeat(n);
        let mut times = vec![];
        for frame in 0..22 {
            let mut input = RawInput::default();
            if frame > 0 {
                input.events.push(Event::Text("a".into()));
            }
            let start = Instant::now();
            let _ = ctx.run(input, |ctx| {
                CentralPanel::default().show(ctx, |ui| {
                    ui.add(
                        TextEdit::multiline(&mut sql)
                            .code_editor()
                            .layouter(&mut layout),
                    )
                    .request_focus();
                });
            });
            if frame > 1 {
                times.push(start.elapsed().as_secs_f64() * 1000.);
            }
        }
        assert!(sql.len() > n * 10);
        times.sort_by(f64::total_cmp);
        println!("{n} lines insertion-to-layout p95 {:.2} ms", times[18]);
    }
}

const COMPLETIONS: [&str; 4] = ["SELECT", "FROM", "WHERE", "ORDER BY"];
pub fn show(ui: &mut Ui, sql: &mut String, popup: &mut Option<usize>, current: &mut usize) {
    let id = ui.make_persistent_id("query-editor");
    if ui.memory(|m| m.has_focus(id))
        && ui.input_mut(|i| i.consume_key(Modifiers::CTRL, Key::Space))
    {
        *popup = Some(0);
    }
    let mut insert = None;
    if let Some(index) = popup {
        if ui.input_mut(|i| i.consume_key(Modifiers::NONE, Key::ArrowDown)) {
            *index = (*index + 1) % COMPLETIONS.len();
        }
        if ui.input_mut(|i| i.consume_key(Modifiers::NONE, Key::ArrowUp)) {
            *index = (*index + COMPLETIONS.len() - 1) % COMPLETIONS.len();
        }
        if ui.input_mut(|i| i.consume_key(Modifiers::NONE, Key::Enter)) {
            insert = Some(COMPLETIONS[*index]);
        }
        if ui.input_mut(|i| i.consume_key(Modifiers::NONE, Key::Escape)) {
            *popup = None;
        }
    }
    let pos = ui.cursor().min;
    let height = ui.text_style_height(&TextStyle::Monospace);
    let clip = ui.clip_rect();
    let first = ((clip.top() - pos.y) / height).max(0.) as usize;
    let last = ((clip.bottom() - pos.y) / height).ceil().max(0.) as usize;
    let count = sql.lines().count().max(1);
    for n in first..last.min(count) {
        let at = pos + vec2(0., height * n as f32);
        if n == *current {
            ui.painter().rect_filled(
                Rect::from_min_size(at, vec2(ui.available_width(), height)),
                0.,
                ui.visuals().faint_bg_color,
            );
        }
        ui.painter().text(
            at,
            Align2::LEFT_TOP,
            (n + 1).to_string(),
            FontId::monospace(12.),
            ui.visuals().weak_text_color(),
        );
    }
    ui.horizontal_top(|ui| {
        ui.add_space(52.);
        let mut out = TextEdit::multiline(sql)
            .id(id)
            .code_editor()
            .layouter(&mut layout)
            .desired_width(f32::INFINITY)
            .show(ui);
        if let Some(cursor) = out.cursor_range {
            *current = cursor.primary.rcursor.row;
            if let Some(word) = insert {
                let range = cursor.as_sorted_char_range();
                let start = sql
                    .char_indices()
                    .nth(range.start)
                    .map_or(sql.len(), |(i, _)| i);
                let end = sql
                    .char_indices()
                    .nth(range.end)
                    .map_or(sql.len(), |(i, _)| i);
                sql.replace_range(start..end, word);
                let caret = text::CCursor::new(range.start + word.chars().count());
                out.state
                    .cursor
                    .set_char_range(Some(text::CCursorRange::one(caret)));
                out.state.store(ui.ctx(), id);
                *popup = None;
            }
            if let Some(index) = *popup {
                let at = out.galley.pos_from_cursor(&cursor.primary).left_bottom()
                    + out.galley_pos.to_vec2();
                Area::new(Id::new("sql-completions"))
                    .order(Order::Foreground)
                    .fixed_pos(at)
                    .interactable(false)
                    .show(ui.ctx(), |ui| {
                        Frame::popup(ui.style()).show(ui, |ui| {
                            for (i, word) in COMPLETIONS.iter().enumerate() {
                                ui.label(if i == index {
                                    RichText::new(*word).strong()
                                } else {
                                    RichText::new(*word)
                                });
                            }
                        });
                    });
            }
        }
    });
}
