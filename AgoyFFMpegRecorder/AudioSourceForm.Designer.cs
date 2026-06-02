namespace AgoyFFMpegRecorder
{
    partial class AudioSourceForm
    {
        /// <summary>
        /// Required designer variable.
        /// </summary>
        private System.ComponentModel.IContainer components = null;

        /// <summary>
        /// Clean up any resources being used.
        /// </summary>
        /// <param name="disposing">true if managed resources should be disposed; otherwise, false.</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        #region Windows Form Designer generated code

        /// <summary>
        /// Required method for Designer support - do not modify
        /// the contents of this method with the code editor.
        /// </summary>
        private void InitializeComponent()
        {
            this.groupBoxAudioMode = new System.Windows.Forms.GroupBox();
            this.radioButtonMixAudio = new System.Windows.Forms.RadioButton();
            this.radioButtonMicOnly = new System.Windows.Forms.RadioButton();
            this.radioButtonComputerOnly = new System.Windows.Forms.RadioButton();
            this.labelSelectMicrophone = new System.Windows.Forms.Label();
            this.comboBoxMicrophone = new System.Windows.Forms.ComboBox();
            this.btnAudioSourceOk = new System.Windows.Forms.Button();
            this.btnAudioSourceDiscard = new System.Windows.Forms.Button();
            this.labelComputerAudioStatus = new System.Windows.Forms.Label();
            this.lblComputerAudioStatusValue = new System.Windows.Forms.Label();
            this.labelAvailableSources = new System.Windows.Forms.Label();
            this.listBoxAllAudioSources = new System.Windows.Forms.ListBox();
            this.groupBoxAudioMode.SuspendLayout();
            this.groupBoxAudioMode.SuspendLayout();
            this.SuspendLayout();
            // 
            // groupBoxAudioMode
            // 
            this.groupBoxAudioMode.Controls.Add(this.radioButtonMixAudio);
            this.groupBoxAudioMode.Controls.Add(this.radioButtonMicOnly);
            this.groupBoxAudioMode.Controls.Add(this.radioButtonComputerOnly);
            this.groupBoxAudioMode.Location = new System.Drawing.Point(12, 12);
            this.groupBoxAudioMode.Name = "groupBoxAudioMode";
            this.groupBoxAudioMode.Size = new System.Drawing.Size(450, 120);
            this.groupBoxAudioMode.TabIndex = 0;
            this.groupBoxAudioMode.TabStop = false;
            this.groupBoxAudioMode.Text = "Audio Recording Mode";
            // 
            // radioButtonMixAudio
            // 
            this.radioButtonMixAudio.AutoSize = true;
            this.radioButtonMixAudio.Location = new System.Drawing.Point(15, 80);
            this.radioButtonMixAudio.Name = "radioButtonMixAudio";
            this.radioButtonMixAudio.Size = new System.Drawing.Size(327, 20);
            this.radioButtonMixAudio.TabIndex = 2;
            this.radioButtonMixAudio.TabStop = true;
            this.radioButtonMixAudio.Text = "Mix computer audio + microphone (requires both)";
            this.radioButtonMixAudio.UseVisualStyleBackColor = true;
            this.radioButtonMixAudio.CheckedChanged += new System.EventHandler(this.RadioButton_CheckedChanged);
            // 
            // radioButtonMicOnly
            // 
            this.radioButtonMicOnly.AutoSize = true;
            this.radioButtonMicOnly.Location = new System.Drawing.Point(15, 50);
            this.radioButtonMicOnly.Name = "radioButtonMicOnly";
            this.radioButtonMicOnly.Size = new System.Drawing.Size(222, 20);
            this.radioButtonMicOnly.TabIndex = 1;
            this.radioButtonMicOnly.TabStop = true;
            this.radioButtonMicOnly.Text = "Microphone or other audio only";
            this.radioButtonMicOnly.UseVisualStyleBackColor = true;
            this.radioButtonMicOnly.CheckedChanged += new System.EventHandler(this.RadioButton_CheckedChanged);
            // 
            // radioButtonComputerOnly
            // 
            this.radioButtonComputerOnly.AutoSize = true;
            this.radioButtonComputerOnly.Location = new System.Drawing.Point(15, 24);
            this.radioButtonComputerOnly.Name = "radioButtonComputerOnly";
            this.radioButtonComputerOnly.Size = new System.Drawing.Size(284, 20);
            this.radioButtonComputerOnly.TabIndex = 0;
            this.radioButtonComputerOnly.TabStop = true;
            this.radioButtonComputerOnly.Text = "Computer audio only (internal system sound)";
            this.radioButtonComputerOnly.UseVisualStyleBackColor = true;
            this.radioButtonComputerOnly.CheckedChanged += new System.EventHandler(this.RadioButton_CheckedChanged);
            // 
            // labelSelectMicrophone
            // 
            this.labelSelectMicrophone.AutoSize = true;
            this.labelSelectMicrophone.Location = new System.Drawing.Point(12, 145);
            this.labelSelectMicrophone.Name = "labelSelectMicrophone";
            this.labelSelectMicrophone.Size = new System.Drawing.Size(197, 16);
            this.labelSelectMicrophone.TabIndex = 1;
            this.labelSelectMicrophone.Text = "Select microphone/audio source:";
            // 
            // comboBoxMicrophone
            // 
            this.comboBoxMicrophone.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList;
            this.comboBoxMicrophone.FormattingEnabled = true;
            this.comboBoxMicrophone.Location = new System.Drawing.Point(12, 165);
            this.comboBoxMicrophone.Name = "comboBoxMicrophone";
            this.comboBoxMicrophone.Size = new System.Drawing.Size(450, 24);
            this.comboBoxMicrophone.TabIndex = 2;
            // 
            // btnAudioSourceOk
            // 
            this.btnAudioSourceOk.Location = new System.Drawing.Point(351, 395);
            this.btnAudioSourceOk.Name = "btnAudioSourceOk";
            this.btnAudioSourceOk.Size = new System.Drawing.Size(111, 29);
            this.btnAudioSourceOk.TabIndex = 6;
            this.btnAudioSourceOk.Text = "OK";
            this.btnAudioSourceOk.UseVisualStyleBackColor = true;
            this.btnAudioSourceOk.Click += new System.EventHandler(this.btnAudioSourceOk_Click);
            // 
            // btnAudioSourceDiscard
            // 
            this.btnAudioSourceDiscard.Location = new System.Drawing.Point(225, 395);
            this.btnAudioSourceDiscard.Name = "btnAudioSourceDiscard";
            this.btnAudioSourceDiscard.Size = new System.Drawing.Size(111, 29);
            this.btnAudioSourceDiscard.TabIndex = 7;
            this.btnAudioSourceDiscard.Text = "Cancel";
            this.btnAudioSourceDiscard.UseVisualStyleBackColor = true;
            this.btnAudioSourceDiscard.Click += new System.EventHandler(this.btnAudioSourceDiscard_Click);
            // 
            // labelComputerAudioStatus
            // 
            this.labelComputerAudioStatus.AutoSize = true;
            this.labelComputerAudioStatus.Location = new System.Drawing.Point(12, 200);
            this.labelComputerAudioStatus.Name = "labelComputerAudioStatus";
            this.labelComputerAudioStatus.Size = new System.Drawing.Size(146, 16);
            this.labelComputerAudioStatus.TabIndex = 3;
            this.labelComputerAudioStatus.Text = "Computer audio status:";
            // 
            // lblComputerAudioStatusValue
            // 
            this.lblComputerAudioStatusValue.AutoSize = true;
            this.lblComputerAudioStatusValue.Location = new System.Drawing.Point(164, 200);
            this.lblComputerAudioStatusValue.Name = "lblComputerAudioStatusValue";
            this.lblComputerAudioStatusValue.Size = new System.Drawing.Size(44, 16);
            this.lblComputerAudioStatusValue.TabIndex = 4;
            this.lblComputerAudioStatusValue.Text = "Status";
            // 
            // labelAvailableSources
            // 
            this.labelAvailableSources.AutoSize = true;
            this.labelAvailableSources.Location = new System.Drawing.Point(12, 230);
            this.labelAvailableSources.Name = "labelAvailableSources";
            this.labelAvailableSources.Size = new System.Drawing.Size(163, 16);
            this.labelAvailableSources.TabIndex = 5;
            this.labelAvailableSources.Text = "All available audio sources:";
            // 
            // listBoxAllAudioSources
            // 
            this.listBoxAllAudioSources.FormattingEnabled = true;
            this.listBoxAllAudioSources.ItemHeight = 16;
            this.listBoxAllAudioSources.Location = new System.Drawing.Point(12, 250);
            this.listBoxAllAudioSources.Name = "listBoxAllAudioSources";
            this.listBoxAllAudioSources.SelectionMode = System.Windows.Forms.SelectionMode.None;
            this.listBoxAllAudioSources.Size = new System.Drawing.Size(450, 132);
            this.listBoxAllAudioSources.TabIndex = 8;
            // 
            // AudioSourceForm
            // 
            this.AutoScaleDimensions = new System.Drawing.SizeF(8F, 16F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.ClientSize = new System.Drawing.Size(484, 436);
            this.Controls.Add(this.listBoxAllAudioSources);
            this.Controls.Add(this.labelAvailableSources);
            this.Controls.Add(this.lblComputerAudioStatusValue);
            this.Controls.Add(this.labelComputerAudioStatus);
            this.Controls.Add(this.btnAudioSourceDiscard);
            this.Controls.Add(this.btnAudioSourceOk);
            this.Controls.Add(this.comboBoxMicrophone);
            this.Controls.Add(this.labelSelectMicrophone);
            this.Controls.Add(this.groupBoxAudioMode);
            this.FormBorderStyle = System.Windows.Forms.FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.Name = "AudioSourceForm";
            this.StartPosition = System.Windows.Forms.FormStartPosition.CenterParent;
            this.Text = "Audio Source Configuration";
            this.groupBoxAudioMode.ResumeLayout(false);
            this.groupBoxAudioMode.PerformLayout();
            this.ResumeLayout(false);
            this.PerformLayout();

        }

        #endregion
        private System.Windows.Forms.GroupBox groupBoxAudioMode;
        private System.Windows.Forms.RadioButton radioButtonMixAudio;
        private System.Windows.Forms.RadioButton radioButtonMicOnly;
        private System.Windows.Forms.RadioButton radioButtonComputerOnly;
        private System.Windows.Forms.Label labelSelectMicrophone;
        private System.Windows.Forms.ComboBox comboBoxMicrophone;
        private System.Windows.Forms.Button btnAudioSourceOk;
        private System.Windows.Forms.Button btnAudioSourceDiscard;
        private System.Windows.Forms.Label labelComputerAudioStatus;
        private System.Windows.Forms.Label lblComputerAudioStatusValue;
        private System.Windows.Forms.Label labelAvailableSources;
        private System.Windows.Forms.ListBox listBoxAllAudioSources;
    }
}