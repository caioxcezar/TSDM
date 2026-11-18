use eframe::egui::{text::LayoutJob, *};
use ropey::Rope;

#[derive(Clone, Copy, PartialEq, Default)]
enum State {
    #[default]
    Normal,
    Comment(u16),
    String,
}

fn tokens(line: &str, mut state: State, mut emit: impl FnMut(&str, usize)) -> State {
    let mut i = 0;
    while i < line.len() {
        let s = &line[i..];
        let first = s.chars().next().unwrap();
        let (size, class) = match state {
            State::Comment(n) if s.starts_with("*/") => {
                state = if n == 1 {
                    State::Normal
                } else {
                    State::Comment(n - 1)
                };
                (2, 1)
            }
            State::Comment(n) if s.starts_with("/*") => {
                state = State::Comment(n.saturating_add(1));
                (2, 1)
            }
            State::Comment(_) => (first.len_utf8(), 1),
            State::String if s.starts_with("''") => (2, 2),
            State::String => {
                if first == '\'' {
                    state = State::Normal
                };
                (first.len_utf8(), 2)
            }
            State::Normal if s.starts_with("--") => (s.len(), 1),
            State::Normal if s.starts_with("/*") => {
                state = State::Comment(1);
                (2, 1)
            }
            State::Normal if first == '\'' => {
                state = State::String;
                (1, 2)
            }
            _ if first.is_alphanumeric() || first == '_' => {
                let end = s
                    .find(|c: char| !c.is_alphanumeric() && c != '_')
                    .unwrap_or(s.len());
                let class = if first.is_numeric() {
                    3
                } else if [
                    "SELECT", "FROM", "TOP", "WHERE", "ORDER", "BY", "NULL", "AS", "INSERT",
                    "UPDATE", "USE", "JOIN",
                ]
                .contains(&s[..end].to_ascii_uppercase().as_str())
                {
                    4
                } else {
                    0
                };
                (end, class)
            }
            _ => (first.len_utf8(), 0),
        };
        emit(&s[..size], class);
        i += size;
    }
    state
}

pub struct Editor {
    text: Rope,
    states: Vec<State>,
    undo: Vec<Rope>,
    redo: Vec<Rope>,
    popup: Option<usize>,
}
impl Editor {
    pub fn new(s: &str) -> Self {
        let mut editor = Self {
            text: Rope::from_str(s),
            states: vec![],
            undo: vec![],
            redo: vec![],
            popup: None,
        };
        editor.rebuild();
        editor
    }
    fn rebuild(&mut self) {
        let mut state = State::Normal;
        self.states = self
            .text
            .lines()
            .map(|line| {
                let old = state;
                state = tokens(&line.to_string(), state, |_, _| {});
                old
            })
            .collect();
    }
    pub fn sql(&self) -> String {
        self.text.to_string()
    }
    pub fn replace(&mut self, start: usize, end: usize, s: &str) {
        self.undo.push(self.text.clone());
        self.redo.clear();
        let first = self.text.char_to_line(start);
        let last = self.text.char_to_line(end);
        self.text.remove(start..end);
        self.text.insert(start, s);
        let after = self.text.char_to_line(start + s.chars().count());
        self.states.splice(
            first + 1..last + 1,
            std::iter::repeat_n(State::Normal, after - first),
        );
        for i in first..self.text.len_lines().saturating_sub(1) {
            let next = tokens(&self.text.line(i).to_string(), self.states[i], |_, _| {});
            if i >= after && self.states[i + 1] == next {
                break;
            }
            self.states[i + 1] = next;
        }
    }
    pub fn show(&mut self, ui: &mut Ui) {
        let height = ui.available_height().min(320.);
        let font = FontId::monospace(14.);
        let row = ui.fonts(|f| f.row_height(&font));
        ScrollArea::vertical()
            .id_salt("rope-scroll")
            .max_height(height)
            .show_rows(ui, row, self.text.len_lines(), |ui, range| {
                if range.is_empty() {
                    return;
                }
                let id = ui.make_persistent_id("rope-view");
                let choices = ["SELECT", "FROM", "WHERE", "ORDER BY"];
                let mut completion = None;
                if ui.memory(|m| m.has_focus(id)) {
                    if ui.input_mut(|i| i.consume_key(Modifiers::CTRL, Key::Space)) {
                        self.popup = Some(0)
                    }
                    if let Some(n) = self.popup.as_mut() {
                        if ui.input_mut(|i| i.consume_key(Modifiers::NONE, Key::ArrowDown)) {
                            *n = (*n + 1) % choices.len()
                        }
                        if ui.input_mut(|i| i.consume_key(Modifiers::NONE, Key::ArrowUp)) {
                            *n = (*n + choices.len() - 1) % choices.len()
                        }
                        if ui.input_mut(|i| i.consume_key(Modifiers::NONE, Key::Enter)) {
                            completion = Some(choices[*n]);
                            self.popup = None
                        }
                        if ui.input_mut(|i| i.consume_key(Modifiers::NONE, Key::Escape)) {
                            self.popup = None
                        }
                    }
                    for (key, redo) in [(Key::Z, false), (Key::Y, true)] {
                        if ui.input_mut(|i| i.consume_key(Modifiers::CTRL, key)) {
                            let (from, to) = if redo {
                                (&mut self.redo, &mut self.undo)
                            } else {
                                (&mut self.undo, &mut self.redo)
                            };
                            if let Some(old) = from.pop() {
                                to.push(std::mem::replace(&mut self.text, old));
                                self.rebuild();
                                ui.ctx().request_repaint();
                                break;
                            }
                        }
                    }
                }
                let first = range.start.min(self.text.len_lines() - 1);
                let start = self.text.line_to_char(first);
                let end = self.text.line_to_char(range.end.min(self.text.len_lines()));
                let mut visible = self.text.slice(start..end).to_string();
                let state = self.states[first];
                let mut layouter = |ui: &Ui, s: &str, _: f32| {
                    let mut job = LayoutJob::default();
                    let colors = [
                        ui.visuals().text_color(),
                        Color32::from_rgb(72, 148, 94),
                        Color32::from_rgb(190, 105, 65),
                        Color32::from_rgb(158, 112, 177),
                        Color32::from_rgb(63, 139, 209),
                    ];
                    let mut state = state;
                    for line in s.split_inclusive('\n') {
                        state = tokens(line, state, |word, class| {
                            job.append(
                                word,
                                0.,
                                TextFormat {
                                    font_id: font.clone(),
                                    color: colors[class],
                                    ..Default::default()
                                },
                            )
                        });
                    }
                    ui.fonts(|f| f.layout_job(job))
                };
                ui.horizontal_top(|ui| {
                    ui.spacing_mut().item_spacing.y = 0.;
                    ui.monospace(
                        range
                            .clone()
                            .map(|i| (i + 1).to_string())
                            .collect::<Vec<_>>()
                            .join("\n"),
                    );
                    let edit = TextEdit::multiline(&mut visible)
                        .id(id)
                        .font(font.clone())
                        .desired_rows(range.len())
                        .desired_width(f32::INFINITY)
                        .layouter(&mut layouter)
                        .show(ui);
                    if let Some(cursor) = edit.cursor_range {
                        let caret = edit
                            .galley
                            .pos_from_cursor(&cursor.primary)
                            .translate(edit.galley_pos.to_vec2());
                        let band = Rect::from_min_max(
                            pos2(edit.response.rect.left(), caret.top()),
                            pos2(edit.response.rect.right(), caret.bottom()),
                        );
                        ui.painter().rect_filled(
                            band,
                            0.,
                            Color32::from_rgba_unmultiplied(90, 150, 190, 24),
                        );
                        if let Some(s) = completion {
                            let i = cursor.primary.ccursor.index.min(visible.chars().count());
                            let b = visible
                                .char_indices()
                                .nth(i)
                                .map_or(visible.len(), |(b, _)| b);
                            visible.insert_str(b, s);
                        }
                        if let Some(n) = self.popup {
                            let pos = edit.galley.pos_from_cursor(&cursor.primary).left_bottom()
                                + edit.galley_pos.to_vec2();
                            Area::new(id.with("choices"))
                                .fixed_pos(pos)
                                .order(Order::Foreground)
                                .show(ui.ctx(), |ui| {
                                    Frame::popup(ui.style()).show(ui, |ui| {
                                        for (i, s) in choices.iter().enumerate() {
                                            ui.selectable_label(i == n, *s)
                                                .on_hover_text("Enter to insert");
                                        }
                                    });
                                });
                        }
                    }
                    if edit.response.changed() || completion.is_some() {
                        self.replace(start, end, &visible)
                    }
                });
            });
    }
}
#[test]
fn typing_cost() {
    for n in [10000, 100000] {
        let mut e = Editor::new(
            &std::env::var("TSDM_EDITOR_CORPUS")
                .map(|dir| std::fs::read_to_string(format!("{dir}/{n}.sql")).unwrap())
                .unwrap_or_else(|_| "SELECT 1;\n".repeat(n)),
        );
        let ctx = Context::default();
        let mut samples = Vec::new();
        for i in 0..51 {
            let _ = ctx.run(RawInput::default(), |ctx| {
                CentralPanel::default().show(ctx, |ui| {
                    let start = std::time::Instant::now();
                    if i > 0 {
                        e.replace(0, 0, "a")
                    }
                    e.show(ui);
                    if i > 0 {
                        samples.push(start.elapsed().as_secs_f64() * 1000.)
                    }
                });
            });
        }
        samples.sort_by(f64::total_cmp);
        println!("{n} lines, p95 {:.3} ms", samples[47]);
    }
}
