using Common.DataModels;
using Common.Helpers;
using NLog;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AgoyFFMpegRecorder
{
    public partial class AudioSourceForm : Form
    {
        private static ILogger logger = LogManager.GetCurrentClassLogger();

        FFMpegHelper ffMpegHelper;
        AppConfig config;

        public AudioSourceForm(FFMpegHelper _ffMpegHelper, AppConfig _config)
        {
            InitializeComponent();
            ffMpegHelper = _ffMpegHelper;
            config = _config;

            InitializeAudioSources();
            LoadCurrentConfiguration();
        }

        private void InitializeAudioSources()
        {
            // Populate all available sources display (read-only, informational)
            listBoxAllAudioSources.Items.Clear();
            listBoxAllAudioSources.Items.AddRange(config.Audio.AvailableAudioSources.ToArray());

            // Populate microphone combo box (exclude computer audio source)
            comboBoxMicrophone.Items.Clear();
            var micSources = config.Audio.AvailableAudioSources
                .Where(s => s != config.Audio.ComputerAudioSourceName)
                .ToList();
            comboBoxMicrophone.Items.AddRange(micSources.ToArray());

            // Set computer audio status
            bool isComputerAudioAvailable = config.Audio.IsComputerAudioSrcAvailable();
            logger.Debug($"Computer audio available: {isComputerAudioAvailable}");
            
            if (isComputerAudioAvailable)
            {
                lblComputerAudioStatusValue.Text = "Available";
                lblComputerAudioStatusValue.ForeColor = Color.Green;
                lblComputerAudioStatusValue.Font = new Font(lblComputerAudioStatusValue.Font, FontStyle.Bold);
                radioButtonComputerOnly.Enabled = true;
                radioButtonMixAudio.Enabled = true;
            }
            else
            {
                lblComputerAudioStatusValue.Text = "NOT Available";
                lblComputerAudioStatusValue.ForeColor = Color.Red;
                lblComputerAudioStatusValue.Font = new Font(lblComputerAudioStatusValue.Font, FontStyle.Bold);
                radioButtonComputerOnly.Enabled = false;
                radioButtonMixAudio.Enabled = false;
            }
        }

        private void LoadCurrentConfiguration()
        {
            // Determine which mode is currently selected based on config
            bool isComputerAudioAvailable = config.Audio.IsComputerAudioSrcAvailable();
            
            if (config.Audio.CombineAudio && isComputerAudioAvailable)
            {
                // Mix mode
                radioButtonMixAudio.Checked = true;
                
                // Select the current microphone source
                string currentMicSource = config.Audio.PreferredAudioSources
                    .FirstOrDefault(s => s != config.Audio.ComputerAudioSourceName);
                
                if (!string.IsNullOrEmpty(currentMicSource) && comboBoxMicrophone.Items.Contains(currentMicSource))
                {
                    comboBoxMicrophone.SelectedItem = currentMicSource;
                }
                else if (comboBoxMicrophone.Items.Count > 0)
                {
                    comboBoxMicrophone.SelectedIndex = 0;
                }
            }
            else if (config.Audio.PreferredAudioSources.Contains(config.Audio.ComputerAudioSourceName))
            {
                // Computer audio only mode
                radioButtonComputerOnly.Checked = true;
            }
            else
            {
                // Microphone only mode
                radioButtonMicOnly.Checked = true;
                
                // Select the current microphone source
                string currentMicSource = config.Audio.PreferredAudioSources.FirstOrDefault();
                
                if (!string.IsNullOrEmpty(currentMicSource) && comboBoxMicrophone.Items.Contains(currentMicSource))
                {
                    comboBoxMicrophone.SelectedItem = currentMicSource;
                }
                else if (comboBoxMicrophone.Items.Count > 0)
                {
                    comboBoxMicrophone.SelectedIndex = 0;
                }
            }

            UpdateControlStates();
        }

        private void RadioButton_CheckedChanged(object sender, EventArgs e)
        {
            UpdateControlStates();
        }

        private void UpdateControlStates()
        {
            // Enable/disable microphone selection based on mode
            if (radioButtonComputerOnly.Checked)
            {
                comboBoxMicrophone.Enabled = false;
                labelSelectMicrophone.Enabled = false;
            }
            else
            {
                comboBoxMicrophone.Enabled = true;
                labelSelectMicrophone.Enabled = true;
            }
        }

        private void btnAudioSourceOk_Click(object sender, EventArgs e)
        {
            // Clear existing preferences
            config.Audio.PreferredAudioSources.Clear();

            if (radioButtonComputerOnly.Checked)
            {
                // Computer audio only
                config.Audio.CombineAudio = false;
                config.Audio.PreferredAudioSources.Add(config.Audio.ComputerAudioSourceName);
                logger.Info("Audio mode: Computer audio only");
            }
            else if (radioButtonMicOnly.Checked)
            {
                // Microphone only
                config.Audio.CombineAudio = false;
                
                if (comboBoxMicrophone.SelectedItem != null)
                {
                    config.Audio.PreferredAudioSources.Add(comboBoxMicrophone.SelectedItem.ToString());
                    logger.Info($"Audio mode: Microphone only - {comboBoxMicrophone.SelectedItem}");
                }
            }
            else if (radioButtonMixAudio.Checked)
            {
                // Mix both
                config.Audio.CombineAudio = true;
                config.Audio.PreferredAudioSources.Add(config.Audio.ComputerAudioSourceName);
                
                if (comboBoxMicrophone.SelectedItem != null)
                {
                    config.Audio.PreferredAudioSources.Add(comboBoxMicrophone.SelectedItem.ToString());
                    logger.Info($"Audio mode: Mix - Computer audio + {comboBoxMicrophone.SelectedItem}");
                }
            }

            // Apply the active audio source configuration
            config.Audio.SetActiveAudioSrc();
            config.Save();
            
            this.Close();
        }

        private void btnAudioSourceDiscard_Click(object sender, EventArgs e)
        {
            logger.Debug("Audio source configuration discarded");
            this.Close();
        }
    }
}
