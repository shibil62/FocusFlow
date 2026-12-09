namespace FocusFlow.App.Pages;

/// <summary>Help text, extracted verbatim from HelpView.java (HTML-like tags: b, i, br).</summary>
internal static class HelpContent
{
    public static readonly (string Title, string[] Paragraphs)[] Groups =
    {
        ("Getting started", new[]
        {
            "<b>1. Add a task.</b> Press <b>Ctrl+N</b> or click <b>New task</b>. Only the title is needed. Everything else is optional.",
            "<b>2. Pick what fits.</b> You can plan <i>when you will work</i> on it (Schedule), say <i>when it must be finished</i> (Deadline), or both.",
            "<b>3. Tick it off.</b> Click the circle in front of a task when it is done. A finished task stops showing on the days after the day you finished it.",
            "<b>4. Check the dashboard.</b> It shows what is planned today, what is overdue and which deadlines need attention first.",
        }),
        ("Colour themes", new[]
        {
            "Pick a look in <b>Settings > Appearance > Colour theme</b>. The same eight colours are used by the desktop widget, and the app icon (title bar, taskbar while the app is open, sidebar and tray) changes colour with the theme.",
            "<b>Classic</b> is the plain light or dark look with a choice of accent colour. The sun/moon button in the sidebar switches back to Classic.",
        }),
        ("Exams and other things that just happen on a day", new[]
        {
            "You do not need a time for everything. In the task editor choose <b>Just a date</b> and pick the day. Example: an exam on 5 December. There is no time, no all-day setting and nothing to tick off.",
            "Until that day you see a countdown (\"In 3 days\"). <b>On the day itself it becomes an emergency</b>: Critical level, red. The day after, it goes by itself (it moves to Completed).",
            "Need a deadline with a date but no time for something you do have to finish? Choose <b>Has a time</b>, turn on <b>Deadline</b> and then <b>Date only (no time)</b>.",
            "Want to study for it across several days? Add a second task with <b>Schedule</b> and <b>All day</b>, and use <b>Until</b> for the last study day.",
        }),
        ("Schedule, deadline and urgency", new[]
        {
            "<b>Schedule</b> is when you plan to work. <b>Deadline</b> is when it has to be finished. They are separate on purpose.",
            "Every task with a deadline gets a level and a score from 0 to 100:<br><b>Comfortable</b> more than a week left.   <b>Approaching</b> getting close.   <b>Urgent</b> within 3 days.   <b>Critical</b> within 24 hours (or due today for date-only deadlines).   <b>Overdue</b> the deadline has passed.",
            "The score also looks at how much work is left (estimated duration and subtasks) and the priority. It is an estimate to help you plan, not a prediction. You can change the thresholds in <b>Settings</b>.",
        }),
        ("Calendar tips", new[]
        {
            "Click or drag on an empty slot to create a task. Drag a task to move it. Drag its bottom edge to change its length.",
            "Tasks can run past midnight (for example 9 PM to 3 AM). Pick the next day as the end date.",
            "Every task has its own colour so you can tell them apart. Change it in the task editor.",
            "Use the arrow keys to move around the calendar. <b>Ctrl+T</b> jumps to today.",
        }),
        ("Desktop calendar widget", new[]
        {
            "A small calendar that lives on your Windows desktop, behind your apps: you only see it when you look at the desktop, and it never covers anything. It shows your tasks. Turn it on in <b>Settings > Desktop widget</b> or from the tray icon.",
            "<b>Point at a date</b> (no click needed): the dates around it zoom, and bubbles show every task on that day. <b>Click a bubble</b> to open the task. Move the mouse away and it zooms back out.",
            "<b>Resize it any way you like</b> by dragging an edge or corner. When it gets small it hides details (first the bubbles and big date, then the weekday row and arrows) so it stays easy to read. In small sizes, hold the pointer on a date to see its tasks in a tip.",
            "<b>Add and manage tasks without opening the app:</b> click the <b>+</b> button to add a task (just a date, or at a time). Click a bubble to see it, rename it, mark it done or delete it. Click the coloured circle on a bubble to tick it off straight away.",
            "<b>It stays on your desktop.</b> Closing the FocusFlow window does not close the widget or your reminders. The app starts with Windows (only the widget and the tray icon appear), and the window opens whenever you want it from the tray icon or the widget's right-click menu. To quit completely, use <b>Quit FocusFlow</b> in either menu.",
            "Scroll the mouse wheel over the dates to change month. <b>Right-click</b> the widget for colours, transparency and options. Drag it to move it.",
        }),
        ("Your data", new[]
        {
            "Everything is stored on this computer in <b>{DATA}</b>. Nothing is uploaded anywhere.",
            "A backup is made automatically once a day. You can also back up, restore or export your tasks in <b>Settings</b>.",
        }),
        ("Keyboard shortcuts", new[]
        {
            "<b>Ctrl+N</b> new task    <b>Ctrl+K</b> search    <b>Ctrl+T</b> today    <b>Ctrl+Z</b> undo    <b>Ctrl+D</b> dark mode    <b>Ctrl+B</b> sidebar<br><b>Ctrl+1</b> to <b>Ctrl+7</b> switch sections    <b>Ctrl+,</b> settings    <b>F1</b> this page    <b>Space</b> pauses the timer",
        }),
        ("Questions", new[]
        {
            "<b>A finished task still shows up?</b> It stays on the day you completed it (so you can see what you did) and then disappears from later days. If an unfinished task keeps showing, check its <i>Until</i> or end date in the editor.",
            "<b>A task is red and I did not expect it?</b> Open it and look at the deadline. A date-only deadline is an emergency for the whole day it is due.",
        }),
    };

    public const string Name = "FocusFlow", Version = "1.0.0", Creator = "Shibil P A", Instagram = "sshbiill", InstagramUrl = "https://www.instagram.com/sshbiill",
        Tagline = "A calendar, task manager and focus timer that tells you which deadline to worry about first.";
}