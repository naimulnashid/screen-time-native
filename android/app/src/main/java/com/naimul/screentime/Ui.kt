package com.naimul.screentime

import android.app.AlertDialog
import android.content.Context
import android.content.res.ColorStateList
import android.graphics.Color
import android.graphics.Typeface
import android.graphics.drawable.ColorDrawable
import android.graphics.drawable.Drawable
import android.graphics.drawable.GradientDrawable
import android.graphics.drawable.InsetDrawable
import android.graphics.drawable.RippleDrawable
import android.graphics.drawable.StateListDrawable
import android.os.Build
import android.text.InputType
import android.text.method.HideReturnsTransformationMethod
import android.text.method.PasswordTransformationMethod
import android.text.TextUtils
import android.util.TypedValue
import android.view.Gravity
import android.view.View
import android.view.ViewGroup
import android.view.ViewGroup.LayoutParams.MATCH_PARENT
import android.view.ViewGroup.LayoutParams.WRAP_CONTENT
import android.widget.EditText
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.Switch
import android.widget.TextView

/**
 * The app's look, in code.
 *
 * The same reason as everything else here: no dependencies, so no Material
 * Components and no AppCompat -- only framework views and drawables, styled to
 * match the PC app. Dark, the default, is true black, with cards lifted by a
 * faint border rather than a shadow (a black shadow on black does nothing).
 * Light is Onyx's own light theme: white cards on a grey page. The accent in
 * both is the green the PC app gives a phone.
 *
 * Read when a view is built, so changing [light] repaints nothing by itself:
 * MainActivity.switchTheme builds the screen again.
 */
object Palette {
    var light = false

    private fun of(dark: Long, light: Long): Int = (if (this.light) light else dark).toInt()

    val BG get() = of(0xFF000000, 0xFFE6E6EA)
    /** Behind the status bar, over content scrolling under it. */
    val SCRIM get() = of(0xF2000000, 0xF2E6E6EA)
    val CARD get() = of(0xFF0E0F11, 0xFFFFFFFF)
    val CARD_BORDER get() = of(0xFF1F2125, 0xFFE3E5EA)
    val INPUT get() = of(0xFF16181B, 0xFFEEF0F3)
    val INPUT_BORDER get() = of(0xFF2A2D33, 0xFFCFD2D9)
    val TEXT get() = of(0xFFF2F2F5, 0xFF16171A)
    val TEXT_DIM get() = of(0xFFA9A9B4, 0xFF52525B)
    /** Faint text: 4.6:1 or better on the page, the floor for small text. */
    val TEXT_FAINT get() = of(0xFF7C7C88, 0xFF64646E)
    val ACCENT get() = of(0xFF3DDC84, 0xFF007A3D)
    val ACCENT_BRIGHT get() = of(0xFF66EDA5, 0xFF006633)
    /** Text on the green: near-black on the bright one (white would be 1.78:1), white on the deep one. */
    val ON_ACCENT get() = of(0xFF06140C, 0xFFFFFFFF)
    val ACCENT_DIM get() = of(0x223DDC84, 0x1A007A3D)
    val WARN get() = of(0xFFF5B83D, 0xFF9A5B00)
    /** Red is for genuine problems only, as in the PC app. */
    val BAD get() = of(0xFFFF6B6B, 0xFFB42318)
    val BAD_DIM get() = of(0x22FF6B6B, 0x1AD92D20)
    /** The touch response on the green, and on everything else. */
    val RIPPLE_ACCENT get() = of(0x33000000, 0x33FFFFFF)
    val RIPPLE get() = of(0x22FFFFFF, 0x1A16171A)
    /** A switch that is off. The framework draws the track at about 30% of its colour. */
    val SWITCH_THUMB get() = of(0xFFBDBDC6, 0xFF80808B)
    val SWITCH_TRACK get() = of(0xFFFFFFFF, 0xFF16171A)
}

/** Figures of one width, so a count does not shift as it changes. */
private const val TABULAR = "tnum"

class Ui(private val context: Context) {

    fun dp(v: Int): Int = (v * context.resources.displayMetrics.density).toInt()
    private fun dpf(v: Int): Float = v * context.resources.displayMetrics.density

    /*
      Geist (SIL Open Font License: android/GEIST-OFL.txt), cut to Western letters:
      whole, it would triple the app. A file per weight, not the variable font,
      whose weight Android 8 ignores.
     */
    private val regular: Typeface = context.resources.getFont(R.font.geist_regular)
    private val medium: Typeface = context.resources.getFont(R.font.geist_medium)

    fun rounded(fill: Int, radius: Int, stroke: Int = 0, strokeColor: Int = Color.TRANSPARENT) =
        GradientDrawable().apply {
            setColor(fill)
            cornerRadius = dpf(radius)
            if (stroke > 0) setStroke(dp(stroke), strokeColor)
        }

    private fun pressable(base: Drawable, radius: Int, ripple: Int): Drawable =
        RippleDrawable(ColorStateList.valueOf(ripple), base, rounded(Color.WHITE, radius))

    fun column(): LinearLayout = LinearLayout(context).apply { orientation = LinearLayout.VERTICAL }

    fun row(): LinearLayout = LinearLayout(context).apply {
        orientation = LinearLayout.HORIZONTAL
        gravity = Gravity.CENTER_VERTICAL
    }

    fun gap(height: Int): View = View(context).apply {
        layoutParams = LinearLayout.LayoutParams(MATCH_PARENT, dp(height))
    }

    fun divider(): View = View(context).apply {
        background = ColorDrawable(Palette.CARD_BORDER)
        layoutParams = LinearLayout.LayoutParams(MATCH_PARENT, dp(1)).apply {
            topMargin = dp(16)
            bottomMargin = dp(16)
        }
    }

    /* ------------------------------------------------------------ text */

    fun text(
        value: String = "",
        size: Float = 14f,
        color: Int = Palette.TEXT_DIM,
        bold: Boolean = false,
    ) = TextView(context).apply {
        text = value
        setTextSize(TypedValue.COMPLEX_UNIT_SP, size)
        setTextColor(color)
        typeface = if (bold) medium else regular
        fontFeatureSettings = TABULAR
        setLineSpacing(0f, 1.2f)
    }

    /**
     * A title TalkBack's heading navigation can find. API 28; on 8.x it is
     * simply read as text.
     */
    fun heading(value: String, size: Float) = text(value, size, Palette.TEXT, bold = true).apply {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.P) isAccessibilityHeading = true
    }

    /**
     * The framework gives a dialog's title and buttons a font of their own, which
     * no theme attribute reaches. The message is its only regular text.
     */
    fun dress(dialog: AlertDialog) {
        fun walk(view: View) {
            if (view is TextView) view.typeface = if (view.id == android.R.id.message) regular else medium
            if (view is ViewGroup) for (i in 0 until view.childCount) walk(view.getChildAt(i))
        }
        dialog.window?.decorView?.let(::walk)
    }

    /** Small caps-style section label above a group of controls. */
    fun overline(value: String) = text(value.uppercase(), 11f, Palette.TEXT_FAINT, bold = true).apply {
        letterSpacing = 0.08f
    }

    /* ----------------------------------------------------------- cards */

    /**
     * A card: a titled panel with its own body column, returned so callers
     * add their controls to it. `subtitle` is a TextView so it can change.
     */
    class Card(val view: LinearLayout, val body: LinearLayout, val subtitle: TextView)

    fun card(title: String, subtitle: String = ""): Card {
        val outer = column().apply {
            background = rounded(Palette.CARD, 18, 1, Palette.CARD_BORDER)
            setPadding(dp(18), dp(18), dp(18), dp(18))
            layoutParams = LinearLayout.LayoutParams(MATCH_PARENT, WRAP_CONTENT).apply {
                topMargin = dp(14)
            }
        }
        outer.addView(heading(title, 17f))
        val sub = text(subtitle, 13.5f, Palette.TEXT_DIM).apply {
            setPadding(0, dp(4), 0, 0)
            visibility = if (subtitle.isEmpty()) View.GONE else View.VISIBLE
        }
        outer.addView(sub)
        val body = column().apply { setPadding(0, dp(14), 0, 0) }
        outer.addView(body)
        return Card(outer, body, sub)
    }

    /* --------------------------------------------------------- buttons */

    enum class Kind { PRIMARY, SECONDARY, QUIET, DANGER }

    fun button(label: String, kind: Kind = Kind.SECONDARY, onClick: () -> Unit) = TextView(context).apply {
        text = label
        gravity = Gravity.CENTER
        setTextSize(TypedValue.COMPLEX_UNIT_SP, 15f)
        typeface = medium
        isClickable = true
        isFocusable = true
        minHeight = dp(48)
        setPadding(dp(18), dp(12), dp(18), dp(12))
        when (kind) {
            Kind.PRIMARY -> {
                setTextColor(Palette.ON_ACCENT)
                background = pressable(rounded(Palette.ACCENT, 14), 14, Palette.RIPPLE_ACCENT)
            }
            Kind.SECONDARY -> {
                setTextColor(Palette.TEXT)
                background = pressable(rounded(Palette.INPUT, 14, 1, Palette.INPUT_BORDER), 14, Palette.RIPPLE)
            }
            Kind.QUIET -> {
                setTextColor(Palette.ACCENT)
                background = pressable(rounded(Color.TRANSPARENT, 14), 14, Palette.ACCENT_DIM)
            }
            Kind.DANGER -> {
                setTextColor(Palette.BAD)
                background = pressable(rounded(Color.TRANSPARENT, 14), 14, Palette.BAD_DIM)
            }
        }
        layoutParams = LinearLayout.LayoutParams(MATCH_PARENT, WRAP_CONTENT).apply { topMargin = dp(10) }
        setOnClickListener { onClick() }
    }

    /** Dims a button that would do nothing just now, and stops it answering. */
    fun enable(button: View, on: Boolean) {
        button.isEnabled = on
        button.alpha = if (on) 1f else 0.6f
    }

    /** Why the card's last action failed, under it; hidden until [say] gives it words. */
    fun error() = text("", 13.5f, Palette.BAD).apply {
        setPadding(0, dp(12), 0, 0)
        visibility = View.GONE
        accessibilityLiveRegion = View.ACCESSIBILITY_LIVE_REGION_POLITE
    }

    fun say(error: TextView, message: String) {
        error.text = message
        error.visibility = if (message.isEmpty()) View.GONE else View.VISIBLE
    }

    /** A small button that sits at the end of a row. */
    fun smallButton(label: String, onClick: () -> Unit) = TextView(context).apply {
        text = label
        setTextSize(TypedValue.COMPLEX_UNIT_SP, 13.5f)
        typeface = medium
        setTextColor(Palette.ON_ACCENT)
        gravity = Gravity.CENTER
        setPadding(dp(14), dp(8), dp(14), dp(8))
        background = pressable(rounded(Palette.ACCENT, 999), 999, Palette.RIPPLE_ACCENT)
        isClickable = true
        setOnClickListener { onClick() }
    }

    /**
     * A bordered icon button for the end of the header: drawn at 40dp, flush
     * with the cards' right edge, inside a 48dp touch target. [label] is what
     * it does, for TalkBack and a long press.
     */
    fun iconButton(icon: Int, label: String, onClick: () -> Unit) = ImageView(context).apply {
        setImageResource(icon)
        imageTintList = ColorStateList.valueOf(Palette.TEXT_DIM)
        background = InsetDrawable(
            pressable(rounded(Palette.CARD, 12, 1, Palette.INPUT_BORDER), 12, Palette.RIPPLE),
            dp(8), dp(4), 0, dp(4),
        )
        setPadding(dp(18), dp(14), dp(10), dp(14))
        contentDescription = label
        tooltipText = label
        isClickable = true
        isFocusable = true
        layoutParams = LinearLayout.LayoutParams(dp(48), dp(48))
        setOnClickListener { onClick() }
    }

    /** A pill label: "On", "Needs attention". */
    fun badge(value: String, fg: Int, bg: Int) = text(value, 12f, fg, bold = true).apply {
        background = rounded(bg, 999)
        setPadding(dp(10), dp(3), dp(10), dp(3))
    }

    /* ---------------------------------------------------------- inputs */

    fun field(hintText: String, inputKind: Int) = EditText(context).apply {
        // An id, so a label can be bound to it with labelFor: TalkBack then
        // reads "Address, edit box" rather than the hint alone,
        // which disappears the moment the field has a value.
        id = View.generateViewId()
        hint = hintText
        inputType = inputKind
        setSingleLine()
        typeface = regular
        setTextColor(Palette.TEXT)
        setHintTextColor(Palette.TEXT_FAINT)
        setTextSize(TypedValue.COMPLEX_UNIT_SP, 15f)
        setPadding(dp(14), dp(12), dp(14), dp(12))
        background = StateListDrawable().apply {
            addState(intArrayOf(android.R.attr.state_focused), rounded(Palette.INPUT, 12, 2, Palette.ACCENT))
            addState(intArrayOf(), rounded(Palette.INPUT, 12, 1, Palette.INPUT_BORDER))
        }
        layoutParams = LinearLayout.LayoutParams(MATCH_PARENT, WRAP_CONTENT)
    }

    fun fieldLabel(value: String) = text(value, 13f, Palette.TEXT_DIM, bold = true).apply {
        setPadding(0, dp(14), 0, dp(6))
    }

    /**
     * A password field with a Show / Hide toggle inside its right edge.
     *
     * Masked by its transformation method, set AFTER `field()` has made it
     * single-line: `setSingleLine()` installs its own transformation, which
     * silently replaced the password one -- every build before 1.5 showed the
     * token in clear. The input type stays a password type throughout, so the
     * keyboard never learns the token.
     */
    fun secretField(hintText: String): Pair<View, EditText> {
        val edit = field(hintText, InputType.TYPE_CLASS_TEXT or InputType.TYPE_TEXT_VARIATION_PASSWORD).apply {
            setPadding(dp(14), dp(12), dp(64), dp(12))
            transformationMethod = PasswordTransformationMethod.getInstance()
            // A password input type switches the field to monospace; the
            // hint must read in the normal face.
            typeface = regular
        }
        val toggle = text("Show", 13f, Palette.ACCENT, bold = true).apply {
            setPadding(dp(14), dp(12), dp(14), dp(12))
            isClickable = true
            setOnClickListener {
                val reveal = edit.transformationMethod is PasswordTransformationMethod
                val at = edit.selectionEnd
                edit.transformationMethod =
                    if (reveal) HideReturnsTransformationMethod.getInstance()
                    else PasswordTransformationMethod.getInstance()
                edit.setSelection(at.coerceAtMost(edit.text.length))
                text = if (reveal) "Hide" else "Show"
            }
        }
        val frame = android.widget.FrameLayout(context).apply {
            addView(edit)
            addView(
                toggle,
                android.widget.FrameLayout.LayoutParams(WRAP_CONTENT, WRAP_CONTENT, Gravity.END or Gravity.CENTER_VERTICAL),
            )
        }
        return frame to edit
    }

    fun switch(checked: Boolean) = Switch(context).apply {
        isChecked = checked
        val states = arrayOf(intArrayOf(android.R.attr.state_checked), intArrayOf())
        thumbTintList = ColorStateList(states, intArrayOf(Palette.ACCENT, Palette.SWITCH_THUMB))
        trackTintList = ColorStateList(states, intArrayOf(Palette.ACCENT, Palette.SWITCH_TRACK))
    }

    /* ------------------------------------------------------ list rows */

    /**
     * A status row: a coloured dot, a title, a line under it, and optionally a
     * control at the end. Used for the permission checklist.
     */
    fun statusRow(dotColor: Int, title: String, detail: String, end: View? = null): LinearLayout {
        val row = row().apply { setPadding(0, dp(8), 0, dp(8)) }
        row.addView(dot(dotColor), LinearLayout.LayoutParams(dp(10), dp(10)).apply { rightMargin = dp(14) })
        val texts = column().apply {
            addView(text(title, 15f, Palette.TEXT, bold = true))
            if (detail.isNotEmpty()) {
                addView(text(detail, 13f, Palette.TEXT_DIM).apply { setPadding(0, dp(2), 0, 0) })
            }
        }
        row.addView(texts, LinearLayout.LayoutParams(0, WRAP_CONTENT, 1f))
        if (end != null) {
            row.addView(end, LinearLayout.LayoutParams(WRAP_CONTENT, WRAP_CONTENT).apply { leftMargin = dp(12) })
        }
        return row
    }

    fun dot(color: Int) = View(context).apply {
        background = GradientDrawable().apply {
            shape = GradientDrawable.OVAL
            setColor(color)
        }
    }

    /** One label/value pair in the status card's grid. */
    fun stat(label: String): Pair<View, TextView> {
        val value = text("", 15f, Palette.TEXT, bold = true).apply {
            maxLines = 2
            ellipsize = TextUtils.TruncateAt.END
        }
        val box = column().apply {
            addView(overline(label))
            addView(value.apply { setPadding(0, dp(4), 0, 0) })
        }
        return box to value
    }
}
