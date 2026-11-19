mod editor;
use std::{
    io::{BufRead, BufReader, Write},
    process::{Command, Stdio},
};
enum Event {
    Columns(Vec<String>),
    Row(Vec<Option<String>>),
}
use eframe::egui::Event as EventCapture;
use eframe::egui::*;
use egui_dock::{DockArea, DockState, NodeIndex, TabViewer};
use std::sync::mpsc::{Receiver, sync_channel};
type Feed = Receiver<Result<Event, String>>;
fn query(ctx: Context, sql: String) -> Feed {
    let (tx, rx) = sync_channel(256);
    std::thread::spawn(move || {
        let run = (|| -> Result<(), Box<dyn std::error::Error>> {
            let mut child = Command::new(std::env::var("TSDM_QUERY")?)
                .arg("R")
                .stdin(Stdio::piped())
                .stdout(Stdio::piped())
                .spawn()?;
            child.stdin.take().unwrap().write_all(sql.as_bytes())?;
            for line in BufReader::new(child.stdout.take().unwrap()).lines() {
                let v: serde_json::Value = serde_json::from_str(&line?)?;
                let ev = match v["ev"].as_str() {
                    Some("columns") => Event::Columns(
                        v["cols"]
                            .as_array()
                            .ok_or("columns")?
                            .iter()
                            .map(|c| c["name"].as_str().unwrap_or("").to_owned())
                            .collect(),
                    ),
                    Some("row") => Event::Row(serde_json::from_value(v["cells"].clone())?),
                    Some("error") => {
                        tx.send(Err(v["text"].to_string()))?;
                        continue;
                    }
                    _ => continue,
                };
                if tx.send(Ok(ev)).is_err() {
                    break;
                }
                ctx.request_repaint();
            }
            child.wait()?;
            Ok(())
        })();
        if let Err(e) = run {
            let _ = tx.send(Err(e.to_string()));
            ctx.request_repaint();
        }
    });
    rx
}
#[derive(Default)]
struct Table {
    columns: Vec<String>,
    rows: Vec<Vec<Option<String>>>,
}
struct Data {
    sql: editor::Editor,
    tables: Vec<Table>,
    feed: Option<Feed>,
    status: String,
    chord: bool,
    menu: Option<usize>,
    paused: bool,
    hidden: bool,
    tree: std::collections::HashMap<String, (Vec<String>, Option<Feed>)>,
    selected: Option<(usize, usize)>,
    end: Option<(usize, usize)>,
    active_set: usize,
    widths: Vec<f32>,
    split: f32,
    bench: bool,
    ticks: Vec<f64>,
    last: std::time::Instant,
}
impl Data {
    fn execute(&mut self, ctx: &Context) {
        self.tables.clear();
        self.feed = Some(query(ctx.clone(), self.sql.sql()));
        self.status = "Executing".into();
    }
    fn tree(&mut self, ui: &mut Ui, path: &[String]) {
        let key = format!("{path:?}");
        let quoted = |s: &str| format!("[{}]", s.replace(']', "]]"));
        let sql = match path {
            [] => "SELECT name FROM sys.databases ORDER BY name".into(),
            [db] => format!(
                "SELECT s.name + '.' + t.name FROM {}.sys.tables t JOIN {}.sys.schemas s ON s.schema_id=t.schema_id",
                quoted(db),
                quoted(db)
            ),
            [db, table] => format!(
                "USE {}; SELECT name FROM sys.columns WHERE object_id=OBJECT_ID(N'{}') ORDER BY column_id",
                quoted(db),
                table.replace('\'', "''")
            ),
            _ => return,
        };
        if self.paused && !self.tree.contains_key(&key) {
            return;
        }
        let (names, feed) = self
            .tree
            .entry(key.clone())
            .or_insert_with(|| (vec![], Some(query(ui.ctx().clone(), sql))));
        if let Some(rx) = feed {
            while let Ok(event) = rx.try_recv() {
                match event {
                    Ok(Event::Row(r)) => names.extend(r.into_iter().flatten()),
                    Err(e) => self.status = e,
                    _ => {}
                }
            }
        }
        for name in names.clone() {
            let mut child = path.to_vec();
            child.push(name.clone());
            if child.len() == 3 {
                ui.label(name);
            } else {
                ui.collapsing(name, |ui| self.tree(ui, &child))
                    .header_response
                    .context_menu(|ui| {
                        if ui.button("Refresh").clicked() {
                            self.tree.remove(&format!("{child:?}"));
                            ui.close_menu();
                        }
                    });
            }
        }
    }
}
impl TabViewer for Data {
    type Tab = String;
    fn title(&mut self, t: &mut String) -> WidgetText {
        t.as_str().into()
    }
    fn ui(&mut self, ui: &mut Ui, t: &mut String) {
        match t.as_str() {
            "Object Explorer" => {
                if ui.button("Refresh").clicked() {
                    self.paused = false;
                    self.tree.clear();
                }
                if ui.button("Stop loading").clicked() {
                    self.paused = true;
                    for (_, feed) in self.tree.values_mut() {
                        *feed = None;
                    }
                }
                self.tree(ui, &[]);
            }
            "Properties" => {
                ui.label("Connection");
                ui.monospace("localhost · 15422");
            }
            _ => {
                ScrollArea::vertical()
                    .id_salt("editor")
                    .max_height(ui.available_height() * 0.45)
                    .show(ui, |ui| {
                        self.sql.show(ui);
                    });
                for (idx, table) in self.tables.iter().enumerate() {
                    ui.push_id(idx, |ui| {
                        if idx>0 {let (_,bar)=ui.allocate_exact_size(vec2(ui.available_width(),5.),Sense::drag());if bar.dragged(){self.split=(self.split+bar.drag_delta().y).max(50.);}}
                        if idx==self.active_set && !ui.ctx().wants_keyboard_input(){
                          if ui.input_mut(|i|i.consume_key(Modifiers::CTRL,Key::A)){self.selected=Some((1,0));self.end=Some((table.rows.len(),table.columns.len().saturating_sub(1)));}
                          if ui.input(|i|i.events.iter().any(|e|matches!(e,EventCapture::Copy))){if let (Some((r,c)),Some((s,l)))=(self.selected,self.end){
                            let tsv=table.rows.iter().skip(r.min(s).saturating_sub(1)).take(r.abs_diff(s)+1).map(|row|row.iter().skip(c.min(l)).take(c.abs_diff(l)+1).map(|v|v.as_deref().unwrap_or("NULL")).collect::<Vec<_>>().join("\t")).collect::<Vec<_>>().join("\n");ui.ctx().copy_text(tsv);
                          }}
                        }
                        let mut scroll=ScrollArea::both();
                        if self.bench {scroll=scroll.vertical_scroll_offset(table.rows.len().saturating_sub(60) as f32*23.);}
                        scroll
                            .max_height(if idx+1<self.tables.len(){self.split}else{ui.available_height().max(100.)})
                            .show_rows(ui, 20., table.rows.len() + 1, |ui, range| {
                                for n in range {
                                    ui.horizontal(|ui| {
                                        if ui.selectable_label(false,if n == 0 {
                                            "#".into()
                                        } else {
                                            n.to_string()
                                        }).clicked(){self.active_set=idx;self.selected=Some((n.max(1),0));self.end=Some((if n==0{table.rows.len()}else{n},table.columns.len().saturating_sub(1)));}
                                        for (c, name) in table.columns.iter().enumerate() {
                                            if self.widths.len()<=c {self.widths.resize(c+1,100.);}
                                            let v = if n == 0 {
                                                Some(name)
                                            } else {
                                                table.rows[n - 1][c].as_ref()
                                            };
                                            let label = match v {
                                                Some(s) => RichText::new(s),
                                                None => RichText::new("NULL").color(Color32::BLACK).background_color(Color32::from_rgb(255,250,205)),
                                            };
                                            let response=ui.add_sized(
                                                    [self.widths[c], 18.],
                                                    SelectableLabel::new(
                                                        self.active_set==idx && matches!((self.selected,self.end),(Some((r,k)),Some((s,l))) if n>=r.min(s) && n<=r.max(s) && c>=k.min(l) && c<=k.max(l)),
                                                        label,
                                                    ),
                                                )
;if response.clicked() || response.hovered() && ui.input(|i|i.pointer.primary_down()) {
                                                if response.clicked() && !ui.input(|i|i.modifiers.shift) || self.selected.is_none(){self.selected=Some((n.max(1),c));}
                                                self.end=Some((if n==0{table.rows.len()}else{n},c));self.active_set=idx;
                                            }
                                            if n==0{let (_,bar)=ui.allocate_exact_size(vec2(4.,18.),Sense::drag());if bar.dragged(){self.widths[c]=(self.widths[c]+bar.drag_delta().x).max(36.);}}
                                        }
                                    });
                                }
                            });
                    });
                }
            }
        }
    }
}
struct App {
    dock: DockState<String>,
    data: Data,
}
impl eframe::App for App {
    fn save(&mut self, store: &mut dyn eframe::Storage) {
        eframe::set_value(store, "dock", &self.dock);
    }
    fn update(&mut self, ctx: &Context, _: &mut eframe::Frame) {
        if self.data.bench {
            let now = std::time::Instant::now();
            if self.data.tables.first().is_some_and(|t| t.rows.len() > 100) {
                self.data
                    .ticks
                    .push((now - self.data.last).as_secs_f64() * 1000.);
            }
            self.data.last = now;
            if self.data.feed.is_none() && !self.data.ticks.is_empty() {
                self.data.ticks.sort_by(f64::total_cmp);
                eprintln!(
                    "{}",
                    std::fs::read_to_string("/proc/self/status")
                        .unwrap_or_default()
                        .lines()
                        .find(|s| s.starts_with("VmHWM:"))
                        .unwrap_or("")
                );
                println!(
                    "rows={} samples={} frame_p95_ms={:.2} viewport_px={:?}",
                    self.data.tables[0].rows.len(),
                    self.data.ticks.len(),
                    self.data.ticks[(self.data.ticks.len() * 95).div_ceil(100) - 1],
                    ctx.screen_rect().size() * ctx.pixels_per_point()
                );
                ctx.send_viewport_cmd(ViewportCommand::Close);
                self.data.bench = false;
            }
            ctx.request_repaint();
        }
        if let Ok(path) = std::env::var("TSDM_CAPTURE") {
            if self.data.feed.is_none()
                && self.data.tables.first().is_some_and(|t| !t.rows.is_empty())
            {
                ctx.send_viewport_cmd(ViewportCommand::Screenshot(UserData::default()));
            }
            ctx.input(|i| {
                for event in &i.events {
                    if let EventCapture::Screenshot { image, .. } = event {
                        use std::io::Write;
                        if let Ok(mut file) = std::fs::File::create(&path) {
                            writeln!(file, "P6\n{} {}\n255", image.width(), image.height())
                                .unwrap();
                            let rgb: Vec<_> = image
                                .pixels
                                .iter()
                                .flat_map(|p| [p.r(), p.g(), p.b()])
                                .collect();
                            file.write_all(&rgb).unwrap();
                            ctx.send_viewport_cmd(ViewportCommand::Close);
                        }
                    }
                }
            });
        }
        if let Some(rx) = &self.data.feed {
            for _ in 0..4096 {
                match rx.try_recv() {
                    Ok(Ok(Event::Columns(c))) => self.data.tables.push(Table {
                        columns: c,
                        rows: vec![],
                    }),
                    Ok(Ok(Event::Row(r))) => {
                        if let Some(t) = self.data.tables.last_mut() {
                            t.rows.push(r)
                        }
                    }
                    Ok(Err(e)) => self.data.status = e,
                    Err(std::sync::mpsc::TryRecvError::Disconnected) => {
                        self.data.feed = None;
                        if self.data.status == "Executing" {
                            self.data.status = "Ready".into();
                        }
                        break;
                    }
                    Err(_) => break,
                }
            }
            if self.data.feed.is_some() {
                ctx.request_repaint();
            }
        }
        if ctx.input_mut(|i| i.consume_key(Modifiers::CTRL, Key::K)) {
            self.data.chord = true;
            self.data.status = "Ctrl+K pressed · Ctrl+C to comment".into();
        }
        if self.data.chord && ctx.input_mut(|i| i.consume_key(Modifiers::CTRL, Key::C)) {
            self.data.sql.replace(0, 0, "-- ");
            self.data.chord = false;
            self.data.status = "Commented first line".into();
        }
        TopBottomPanel::top("commands").show(ctx, |ui| {
            let alt = ctx.input(|i| i.modifiers.alt);
            let previous =
                ctx.data_mut(|d| d.get_temp::<bool>(Id::new("previous-alt")).unwrap_or(false));
            ctx.data_mut(|d| d.insert_temp(Id::new("previous-alt"), alt));
            if alt && !previous {
                self.data.menu = Some(0);
            }
            if let Some(index) = self.data.menu {
                if ctx.input_mut(|i| i.consume_key(Modifiers::NONE, Key::ArrowRight)) {
                    self.data.menu = Some((index + 1) % 10);
                }
                if ctx.input_mut(|i| i.consume_key(Modifiers::NONE, Key::ArrowLeft)) {
                    self.data.menu = Some((index + 9) % 10);
                }
                if ctx.input_mut(|i| i.consume_key(Modifiers::NONE, Key::Escape)) {
                    self.data.menu = None;
                }
            }
            menu::bar(ui, |ui| {
                for (index, name) in [
                    "File",
                    "Edit",
                    "View",
                    "Query",
                    "Git",
                    "Project",
                    "Tools",
                    "Extensions",
                    "Window",
                    "Help",
                ]
                .into_iter()
                .enumerate()
                {
                    let menu = ui.menu_button(name, |ui| match name {
                        "File" => {
                            ui.menu_button("New", |ui|{
                                if ui.button("Query").clicked(){self.data.sql=editor::Editor::new("");ui.close_menu();}
                            });
                        }
                        "View" => {
                            widgets::global_theme_preference_buttons(ui);
                        }
                        "Query" => {
                            if ui.button("Execute").clicked() {
                                self.data.execute(ctx);
                                ui.close_menu();
                            }
                        }
                        "Window" => {
                            if ui
                                .checkbox(&mut self.data.hidden, "Edge Properties")
                                .changed()
                            {
                                if self.data.hidden {
                                    if let Some(tab) = self.dock.find_tab(&"Properties".to_owned())
                                    {
                                        self.dock.remove_tab(tab);
                                    }
                                } else {
                                    self.dock.push_to_focused_leaf("Properties".into());
                                }
                            }
                        }
                        _ => {
                            ui.label(name);
                        }
                    });
                    if self.data.menu == Some(index) {
                        menu.response.request_focus();
                        if ctx.input_mut(|i| i.consume_key(Modifiers::NONE, Key::ArrowDown)) {
                            ctx.input_mut(|i| {
                                i.events.push(EventCapture::Key {
                                    key: Key::Enter,
                                    physical_key: None,
                                    pressed: true,
                                    repeat: false,
                                    modifiers: Modifiers::NONE,
                                })
                            });
                            self.data.menu = None;
                            ctx.request_repaint();
                        }
                    }
                }
            });
            ui.separator();
            ui.horizontal(|ui| {
                if ui
                    .button("▶ Execute")
                    .on_hover_text("Execute this document")
                    .clicked()
                {
                    self.data.execute(ctx);
                }
                if ui
                    .add_enabled(self.data.feed.is_some(), Button::new("■ Stop"))
                    .on_hover_text("Stop receiving rows")
                    .clicked()
                {
                    self.data.feed = None;
                }
                widgets::global_theme_preference_buttons(ui);
            });
        });
        TopBottomPanel::bottom("status").show(ctx, |ui| {
            ui.label(&self.data.status);
        });
        if self.data.hidden {
            SidePanel::right("edge")
                .resizable(false)
                .default_width(75.)
                .show(ctx, |ui| {
                    ui.label("Properties").on_hover_ui(|ui| {
                        ui.label("localhost · 15422");
                    });
                });
        }
        CentralPanel::default().show(ctx, |ui| {
            DockArea::new(&mut self.dock).show_inside(ui, &mut self.data);
        });
    }
}
fn main() -> eframe::Result<()> {
    let launched = std::time::Instant::now();
    eframe::run_native(
        "TSDM",
        eframe::NativeOptions {
            renderer: eframe::Renderer::Wgpu,
            viewport: if std::env::var_os("TSDM_SCROLL").is_some() {
                ViewportBuilder::default()
                    .with_window_type(X11WindowType::Dialog)
                    .with_inner_size([1920., 1080.])
                    .with_min_inner_size([1920., 1080.])
                    .with_max_inner_size([1920., 1080.])
                    .with_resizable(false)
            } else {
                ViewportBuilder::default().with_inner_size([1280., 800.])
            },
            ..Default::default()
        },
        Box::new(move |cc| {
            eprintln!("startup_to_creation_ms={}", launched.elapsed().as_millis());
            if let Ok(scale) = std::env::var("TSDM_ZOOM") {
                cc.egui_ctx.set_zoom_factor(scale.parse()?);
            }
            let mut dock = DockState::new(vec!["Query.sql".to_owned()]);
            let [doc, _] = dock.main_surface_mut().split_left(
                NodeIndex::root(),
                0.22,
                vec!["Object Explorer".into()],
            );
            dock.main_surface_mut()
                .split_right(doc, 0.78, vec!["Properties".into()]);
            let dock = cc
                .storage
                .and_then(|s| eframe::get_value(s, "dock"))
                .unwrap_or(dock);
            let sql = std::env::args()
                .nth(1)
                .map(std::fs::read_to_string)
                .transpose()?
                .unwrap_or_else(|| "SELECT TOP (100) *\nFROM TsdmSpike.dbo.Mixed;".into());
            let hidden = dock.find_tab(&"Properties".into()).is_none();
            let mut data = Data {
                sql: editor::Editor::new(&sql),
                tables: vec![],
                feed: None,
                status: "Ready".into(),
                chord: false,
                menu: None,
                paused: false,
                hidden,
                tree: Default::default(),
                selected: None,
                end: None,
                active_set: 0,
                widths: vec![],
                split: 200.,
                bench: std::env::var_os("TSDM_SCROLL").is_some(),
                ticks: vec![],
                last: std::time::Instant::now(),
            };
            if let Ok(theme) = std::env::var("TSDM_THEME") {
                cc.egui_ctx.set_theme(if theme == "light" {
                    Theme::Light
                } else {
                    Theme::Dark
                });
            }
            if std::env::var_os("TSDM_RUN").is_some() {
                data.execute(&cc.egui_ctx);
            }
            Ok(Box::new(App { dock, data }))
        }),
    )
}
